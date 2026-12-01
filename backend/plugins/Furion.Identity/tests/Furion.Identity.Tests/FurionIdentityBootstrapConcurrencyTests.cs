// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域首次引导的并发互斥测试
/// </summary>
/// <remarks>
/// 多个启动并发执行时以数据目录锁文件串行引导。
/// 最终只有一个管理员并写出初始凭据。
/// </remarks>
public sealed class FurionIdentityBootstrapConcurrencyTests
{
    /// <summary>
    /// 测试用口令哈希器
    /// </summary>
    private static readonly PasswordHasher<FurionIdentityUser> s_testHasher = new();

    /// <summary>
    /// 验证 8 个并发启动只创建一个管理员并写出凭据
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EightConcurrentStartAsync_MigratesOnceAndCreatesSingleAdmin(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-bootstrap-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        var dataPath = Path.Combine(directory, "plugin-data");
        try
        {
            var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite($"Data Source={databasePath}")
                .Options;
            var starts = Enumerable.Range(0, 8)
                .Select(_ => Task.Run(async () =>
                {
                    await using var context = new FurionIdentityDbContext(options);
                    await CreateBootstrapper(context, dataPath).StartAsync(cancellationToken);
                }, cancellationToken))
                .ToArray();
            await Task.WhenAll(starts);

            await using var verify = new FurionIdentityDbContext(options);
            var admin = await verify.Users.SingleAsync(candidate => candidate.Username == FurionIdentityBootstrapper.InitialAdminUserName, cancellationToken);
            var adminRole = await verify.Roles.SingleAsync(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName, cancellationToken);
            await Assert.That(await verify.Users.CountAsync(cancellationToken)).IsEqualTo(1);
            await Assert.That(await verify.UserRoles.AnyAsync(link => link.UserId == admin.Id && link.RoleId == adminRole.Id, cancellationToken)).IsTrue();
            await Assert.That(File.Exists(Path.Combine(dataPath, FurionIdentityBootstrapper.InitialAdminFileName))).IsTrue();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 创建引导器
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <returns>引导器</returns>
    private static FurionIdentityBootstrapper CreateBootstrapper(FurionIdentityDbContext db, string dataPath)
        => new(db, new FurionIdentitySettings(new FurionIdentityOptions()), NullLogger<FurionIdentityBootstrapper>.Instance, s_testHasher, dataPath, new TestEnvironment(Environments.Development), notice: null);

    /// <summary>
    /// 删除临时目录，失败时忽略
    /// </summary>
    /// <param name="directory">目录路径</param>
    private static void TryDeleteDirectory(string directory)
    {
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

    /// <summary>
    /// 测试用宿主环境
    /// </summary>
    /// <param name="environmentName">环境名</param>
    private sealed class TestEnvironment(string environmentName) : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = environmentName;

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Identity.Tests";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.GetTempPath();

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
