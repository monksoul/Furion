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
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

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
    /// 验证并发引导竞争下只执行一次引导且锁文件不被删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LockFileDeletionRace_AdmitsSingleBootstrap(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-lock-race-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        var dataPath = Path.Combine(directory, "plugin-data");
        try
        {
            var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite($"Data Source={databasePath}")
                .Options;
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
            {
                await using var context = new FurionIdentityDbContext(options);
                await CreateBootstrapper(context, dataPath).StartAsync(cancellationToken);
            }, cancellationToken)));

            var lockPath = Path.Combine(dataPath, FurionIdentityBootstrapper.BootstrapLockFileName);
            await Assert.That(File.Exists(lockPath)).IsTrue()
                .Because("a concurrent release must not delete the lock file while another bootstrap may observe it.");
            await using var exclusive = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            await Assert.That(exclusive.CanWrite).IsTrue();

            await using var verify = new FurionIdentityDbContext(options);
            await Assert.That(await verify.Users.CountAsync(candidate => candidate.Username == FurionIdentityBootstrapper.InitialAdminUserName, cancellationToken)).IsEqualTo(1);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证引导后数据库旁路文件与数据目录只允许属主访问
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Bootstrap_RestrictsWalShmAndDataDirectory(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-sidecar-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var dataPath = Path.Combine(directory, "plugin-data");
        var databasePath = Path.Combine(dataPath, "furion-identity.db");
        try
        {
            var optionsBuilder = new DbContextOptionsBuilder<FurionIdentityDbContext>();
            new FurionIdentitySqliteDatabase(dataPath, "furion-identity").Configure(optionsBuilder, connectionString: null);
            await using var context = new FurionIdentityDbContext(optionsBuilder.Options);
            await CreateBootstrapper(context, dataPath).StartAsync(cancellationToken);

            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                var sidecar = databasePath + suffix;
                await Assert.That(File.Exists(sidecar)).IsTrue()
                    .Because("SQLite WAL mode creates the sidecar file while the connection is open.");
                await AssertOwnerOnlyAsync(sidecar);
            }

            await AssertDirectoryOwnerOnlyAsync(dataPath);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 断言文件只允许属主读写
    /// </summary>
    /// <param name="path">文件路径</param>
    private static async Task AssertOwnerOnlyAsync(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            AssertWindowsOwnerOnlyAsync(path);
            return;
        }

        await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <summary>
    /// 断言目录只允许属主访问
    /// </summary>
    /// <param name="path">目录路径</param>
    private static async Task AssertDirectoryOwnerOnlyAsync(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            AssertWindowsOwnerOnlyDirectory(path);
            return;
        }

        await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// 断言 Windows 文件 ACL 只允许当前用户、SYSTEM 与管理员组
    /// </summary>
    /// <param name="path">文件路径</param>
    [SupportedOSPlatform("windows")]
    private static void AssertWindowsOwnerOnlyAsync(string path)
    {
        var security = new FileInfo(path).GetAccessControl();
        AssertWindowsOwnerOnly(path, security.GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier)), security.AreAccessRulesProtected);
    }

    /// <summary>
    /// 断言 Windows 目录 ACL 只允许当前用户、SYSTEM 与管理员组，并带继承标记
    /// </summary>
    /// <param name="path">目录路径</param>
    [SupportedOSPlatform("windows")]
    private static void AssertWindowsOwnerOnlyDirectory(string path)
    {
        var security = new DirectoryInfo(path).GetAccessControl();
        AssertWindowsOwnerOnly(path, security.GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier)), security.AreAccessRulesProtected);
    }

    /// <summary>
    /// 断言访问规则集合只包含允许的账号
    /// </summary>
    /// <param name="path">检查的路径</param>
    /// <param name="rules">访问规则</param>
    /// <param name="protectedAcl">是否关闭继承</param>
    [SupportedOSPlatform("windows")]
    private static void AssertWindowsOwnerOnly(string path, AuthorizationRuleCollection rules, bool protectedAcl)
    {
        var currentUser = WindowsIdentity.GetCurrent().User;
        SecurityIdentifier[] permitted =
        [
            currentUser!,
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
        ];
        var fileRules = rules.Cast<FileSystemAccessRule>().ToArray();
        var summary = string.Join("; ", fileRules.Select(rule => $"{rule.IdentityReference}:{rule.FileSystemRights}:{rule.AccessControlType}"));
        if (!protectedAcl || fileRules.Length == 0 || fileRules.Any(rule => rule.AccessControlType != AccessControlType.Allow))
        {
            throw new InvalidOperationException($"the sensitive ACL must be protected and only contain allow rules. path={path} protected={protectedAcl} rules=[{summary}]");
        }

        foreach (var rule in fileRules)
        {
            if (!permitted.Contains((SecurityIdentifier)rule.IdentityReference))
            {
                throw new InvalidOperationException($"unexpected identity {rule.IdentityReference} in the sensitive ACL. path={path}");
            }
        }
    }

    /// <summary>
    /// 验证引导结束后锁文件保留，且可以被独占重新打开
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BootstrapLock_AfterStart_RemainsAndCanBeTakenExclusively(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-bootstrap-lock-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "identity.db");
        var dataPath = Path.Combine(directory, "plugin-data");
        try
        {
            var options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite($"Data Source={databasePath}")
                .Options;
            await using (var context = new FurionIdentityDbContext(options))
            {
                await CreateBootstrapper(context, dataPath).StartAsync(cancellationToken);
            }

            var lockPath = Path.Combine(dataPath, FurionIdentityBootstrapper.BootstrapLockFileName);
            await Assert.That(File.Exists(lockPath)).IsTrue()
                .Because("the bootstrap lock file must stay on disk so a concurrent start never observes a half-deleted lock.");
            await using var exclusive = new FileStream(lockPath, new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None
            });
            await Assert.That(exclusive.CanWrite).IsTrue()
                .Because("the lock must be released when bootstrap finishes.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDirectory(directory);
        }
    }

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
