// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域 SQLite 数据库连接测试
/// </summary>
public sealed class FurionIdentitySqliteDatabaseTests
{
    /// <summary>
    /// 验证带附加参数的连接串按数据源建目录
    /// </summary>
    [Test]
    public async Task Configure_ConnectionWithTrailingParameters_UsesDataSourceOnly()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-id-provider-" + Guid.NewGuid().ToString("N"));
        var dbFile = Path.Combine(directory, "identity.db");
        var connectionString = $"Data Source={dbFile};Password=secret;Cache=Shared;Pooling=False";
        var builder = new DbContextOptionsBuilder<FurionIdentityDbContext>();

        new FurionIdentitySqliteDatabase(directory, "identity")
            .Configure(builder, connectionString);

        await Assert.That(Directory.Exists(directory)).IsTrue();
        using var context = new FurionIdentityDbContext(builder.Options);
        await Assert.That(context.Database.GetDbConnection()).IsNotNull();
    }

    /// <summary>
    /// 验证连接串为空时使用默认位置建库
    /// </summary>
    [Test]
    public async Task Configure_NullConnection_UsesDefaultLocation()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-id-default-" + Guid.NewGuid().ToString("N"));
        var builder = new DbContextOptionsBuilder<FurionIdentityDbContext>();

        new FurionIdentitySqliteDatabase(directory, "identity")
            .Configure(builder, connectionString: null);

        await Assert.That(Directory.Exists(directory)).IsTrue();
    }

    /// <summary>
    /// 验证宿主连接串的池化被强制关闭
    /// </summary>
    /// <remarks>
    /// 库文件必须能在卸载时删除，池化连接不得保留。
    /// </remarks>
    [Test]
    public async Task BuildConnectionString_CustomPooling_IsForcedOff()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-id-pool-" + Guid.NewGuid().ToString("N"));
        var database = new FurionIdentitySqliteDatabase(directory, "identity");

        var pooled = new SqliteConnectionStringBuilder(database.BuildConnectionString($"Data Source={Path.Combine(directory, "identity.db")};Pooling=True;Cache=Shared"));
        var @default = new SqliteConnectionStringBuilder(database.BuildConnectionString(null));

        await Assert.That(pooled.Pooling).IsFalse();
        await Assert.That(pooled.Cache.ToString()).IsEqualTo("Shared");
        await Assert.That(@default.Pooling).IsFalse();
        await Assert.That(@default.DataSource).EndsWith("identity.db");
    }

    /// <summary>
    /// 验证检查点成功并截断 WAL
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Checkpoint_TruncatesWalForSelfContainedBackup(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-id-checkpoint-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var dbFile = Path.Combine(directory, "identity.db");
        var connectionString = new FurionIdentitySqliteDatabase(directory, "identity").BuildConnectionString(null);
        try
        {
            await using (var connection = new SqliteConnection(connectionString))
            {
                await connection.OpenAsync(cancellationToken);
                await using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA journal_mode=WAL;";
                    _ = await command.ExecuteNonQueryAsync(cancellationToken);
                }

                await using (var command = connection.CreateCommand())
                {
                    command.CommandText = "CREATE TABLE Probe (Id INTEGER PRIMARY KEY, Value TEXT NOT NULL); INSERT INTO Probe (Value) VALUES ('kept');";
                    _ = await command.ExecuteNonQueryAsync(cancellationToken);
                }

                var walFile = dbFile + "-wal";
                await Assert.That(File.Exists(walFile)).IsTrue();
                await Assert.That(new FileInfo(walFile).Length).IsGreaterThan(0);

                var checkpointed = FurionIdentitySqliteDatabase.Checkpoint(connectionString);

                await Assert.That(checkpointed).IsTrue();
                await Assert.That(File.Exists(walFile) ? new FileInfo(walFile).Length : 0).IsEqualTo(0);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证关闭池化后库文件可被删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Configure_AfterUse_DatabaseFileCanBeDeleted(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-id-delete-" + Guid.NewGuid().ToString("N"));
        var dbFile = Path.Combine(directory, "identity.db");
        var builder = new DbContextOptionsBuilder<FurionIdentityDbContext>();
        new FurionIdentitySqliteDatabase(directory, "identity").Configure(builder, $"Data Source={dbFile};Pooling=True");

        using (var context = new FurionIdentityDbContext(builder.Options))
        {
            await context.Database.EnsureCreatedAsync(cancellationToken);
        }

        File.Delete(dbFile);
        await Assert.That(File.Exists(dbFile)).IsFalse();
    }
}
