// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Furion.Plugins.Scope;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Furion.Identity.Data;

/// <summary>
/// 身份域的 SQLite 数据库连接
/// </summary>
/// <param name="defaultDirectory">默认数据目录</param>
/// <param name="pluginId">插件标识</param>
internal sealed class FurionIdentitySqliteDatabase(string defaultDirectory, string pluginId)
{
    /// <summary>
    /// 把上下文接到 SQLite 数据库
    /// </summary>
    /// <param name="options">上下文选项构建器</param>
    /// <param name="connectionString">连接字符串，为空时使用默认库文件</param>
    public void Configure(DbContextOptionsBuilder options, string? connectionString)
    {
        var effective = BuildConnectionString(connectionString);
        EnsureDirectory(effective);
        RestrictDatabaseFile(effective);
        options.UseSqlite(effective);
    }

    /// <summary>
    /// 生成实际使用的连接串
    /// </summary>
    /// <remarks>
    /// 必须关闭连接池，否则池化连接会一直占着库文件，插件卸载删不掉文件。
    /// 宿主自带连接串的数据源与其余参数保持原样。
    /// </remarks>
    /// <param name="connectionString">宿主给的连接串，为空时用默认库文件</param>
    /// <returns>关闭连接池后的连接串</returns>
    internal string BuildConnectionString(string? connectionString)
    {
        var builder = string.IsNullOrWhiteSpace(connectionString)
            ? new SqliteConnectionStringBuilder { DataSource = Path.Combine(defaultDirectory, pluginId + ".db") }
            : new SqliteConnectionStringBuilder(connectionString);
        builder.Pooling = false;
        return builder.ToString();
    }

    /// <summary>
    /// 合并 WAL 并截断日志
    /// </summary>
    /// <remarks>
    /// 成功时停机后直接备份主库文件即得到完整数据。
    /// 库文件不存在或检查点被占用时返回假。
    /// </remarks>
    /// <param name="connectionString">SQLite 连接字符串</param>
    /// <returns>WAL 检查点成功时为真，否则为假</returns>
    /// <exception cref="ArgumentNullException">连接字符串为 null 时抛出</exception>
    /// <exception cref="ArgumentException">连接字符串为空或只含空白时抛出</exception>
    /// <exception cref="SqliteException">检查点执行失败时抛出</exception>
    public static bool Checkpoint(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        if (!TryResolveDatabaseFile(connectionString, out var path) || !File.Exists(path))
        {
            return false;
        }

        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        var busy = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        return busy == 0;
    }

    /// <summary>
    /// 停机时对插件数据库执行检查点
    /// </summary>
    /// <remarks>
    /// 插件入口停机时调用，缺少插件环境或选项时静默跳过。
    /// </remarks>
    /// <param name="services">插件服务提供器</param>
    /// <exception cref="ArgumentNullException">插件服务提供器为空时抛出</exception>
    public static void CheckpointFromServices(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.GetService<IFurionPluginEnvironment>() is not { } environment
            || services.GetService<IOptions<FurionIdentityOptions>>() is not { } options)
        {
            return;
        }

        var connectionString = new FurionIdentitySqliteDatabase(environment.DataPath, environment.PluginId).BuildConnectionString(options.Value.ConnectionString);
        Checkpoint(connectionString);
    }

    /// <summary>
    /// 收紧数据库文件与旁路文件的访问权限
    /// </summary>
    /// <remarks>
    /// 库文件含口令散列、令牌版本与审计记录。
    /// WAL 模式会生成 -wal 与 -shm 旁路文件，同样收紧。
    /// </remarks>
    /// <param name="connectionString">SQLite 连接字符串</param>
    /// <exception cref="InvalidOperationException">无法收紧访问时抛出</exception>
    public static void RestrictDatabaseFiles(string connectionString)
    {
        RestrictDatabaseFile(connectionString);
        if (!TryResolveDatabaseFile(connectionString, out var path))
        {
            return;
        }

        foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
        {
            var candidate = path + suffix;
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                FurionIdentitySigningSecretStore.SensitiveFileAccess.EnsureRestricted(candidate);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"Failed to restrict the identity database sidecar file access at {candidate}; make the plugin data directory writable and allow restricting the file access to the current account.",
                    exception);
            }
        }
    }

    /// <summary>
    /// 按连接串创建库文件目录
    /// </summary>
    /// <param name="connectionString">SQLite 连接字符串</param>
    private static void EnsureDirectory(string connectionString)
    {
        if (!TryResolveDatabaseFile(connectionString, out var path))
        {
            return;
        }

        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        try
        {
            FurionIdentitySigningSecretStore.SensitiveFileAccess.EnsureRestrictedDirectory(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"Failed to restrict the identity data directory access at {directory}; make the plugin data directory writable and allow restricting the directory access to the current account.",
                exception);
        }
    }

    /// <summary>
    /// 收紧数据库文件访问权限
    /// </summary>
    /// <remarks>
    /// 库文件含口令散列、令牌版本与审计记录。
    /// 文件不存在时先建空文件再收紧权限。
    /// 外部连接串指向的库文件同样收紧。
    /// </remarks>
    /// <param name="connectionString">SQLite 连接字符串</param>
    /// <exception cref="InvalidOperationException">无法收紧访问时抛出</exception>
    private static void RestrictDatabaseFile(string connectionString)
    {
        if (!TryResolveDatabaseFile(connectionString, out var path))
        {
            return;
        }

        try
        {
            FurionIdentitySigningSecretStore.SensitiveFileAccess.EnsureRestricted(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"Failed to restrict the identity database file access at {path}; make the plugin data directory writable and allow restricting the file access to the current account.",
                exception);
        }
    }

    /// <summary>
    /// 解析连接串指向的物理库文件路径
    /// </summary>
    /// <param name="connectionString">SQLite 连接字符串</param>
    /// <param name="path">解析出的绝对路径</param>
    /// <returns>连接串指向物理文件时为真</returns>
    private static bool TryResolveDatabaseFile(string connectionString, [NotNullWhen(true)] out string? path)
    {
        path = null;
        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dataSource = builder.DataSource;
        if (string.IsNullOrEmpty(dataSource)
            || dataSource.StartsWith(':')
            || builder.Mode == SqliteOpenMode.Memory)
        {
            return false;
        }

        path = Path.GetFullPath(dataSource);
        return true;
    }
}
