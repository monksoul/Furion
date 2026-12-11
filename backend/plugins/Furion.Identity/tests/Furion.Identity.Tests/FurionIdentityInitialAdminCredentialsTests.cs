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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace Furion.Identity.Tests;

/// <summary>
/// 初始管理员凭据文件的加固测试
/// </summary>
/// <remarks>
/// 凭据文件收紧为属主读写，Windows 另允许系统账号与管理员组。
/// 删除失败必须记录警告并在下一次启动后重试删除。
/// 文件超过 24 小时未登录时重新生成口令并同步更新账号散列。
/// </remarks>
public sealed class FurionIdentityInitialAdminCredentialsTests
{
    /// <summary>
    /// 测试用口令哈希器
    /// </summary>
    private static readonly PasswordHasher<FurionIdentityUser> s_testHasher = new();

    /// <summary>
    /// 凭据文件反序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// 验证凭据文件按平台收紧访问
    /// </summary>
    /// <remarks>
    /// Windows 断言 ACL 已断开继承且只含当前账号、系统账号与管理员组。
    /// Unix 断言文件模式只有属主读写。
    /// 两种平台都断言临时文件已经搬走。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CredentialsFile_IsOwnerOnlyOnWindowsAndUnix(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            var bootstrapper = CreateBootstrapper(db, new RecordingLogger<FurionIdentityBootstrapper>(), directory);
            await bootstrapper.StartAsync(cancellationToken);

            var path = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(File.Exists(path + ".tmp")).IsFalse();
            if (OperatingSystem.IsWindows())
            {
                await AssertWindowsOwnerOnlyDaclAsync(path);
            }
            else
            {
                await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证删除失败记录警告且重启后重试删除
    /// </summary>
    /// <remarks>
    /// 第一次删除被文件系统拒绝，凭据文件必须保留并记录一条警告。
    /// 解除占用后新建凭据记录器模拟重启，再删一次必须成功且不再记录警告。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteFailure_LogsWarningAndIsRetriedOnNextStartup(CancellationToken cancellationToken)
    {
        var directory = CreateTempDirectory();
        var path = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
        try
        {
            await File.WriteAllTextAsync(path, """{"username":"furion","password":"Retry-Credentials-2026!"}""", cancellationToken);
            var logger = new RecordingLogger<FurionIdentityInitialAdminNotice>();
            var notice = new FurionIdentityInitialAdminNotice(directory, logger);

            BlockDeletion(directory, path);
            notice.DeleteFor(FurionIdentityBootstrapper.InitialAdminUserName);

            await Assert.That(File.Exists(path)).IsTrue();
            var warnings = logger.Messages(LogLevel.Warning);
            await Assert.That(warnings).Count().IsEqualTo(1);
            await Assert.That(warnings[0]).Contains(path);
            await Assert.That(warnings[0]).Contains("plaintext");

            UnblockDeletion(directory, path);
            var restarted = new FurionIdentityInitialAdminNotice(directory, logger);
            restarted.DeleteFor(FurionIdentityBootstrapper.InitialAdminUserName);

            await Assert.That(File.Exists(path)).IsFalse();
            await Assert.That(logger.Messages(LogLevel.Warning)).Count().IsEqualTo(1);
        }
        finally
        {
            UnblockDeletion(directory, path);
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证超过 24 小时未登录的凭据文件重新生成口令
    /// </summary>
    /// <remarks>
    /// 库内已有用户时再次启动，旧文件按生成时间判定过期。
    /// 新口令必须写回文件并同步更新库内散列，旧口令同时作废。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UnusedCredentials_ExpireAndAreRegenerated(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var start = new DateTimeOffset(2026, 11, 19, 0, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(start);
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
            var logger = new RecordingLogger<FurionIdentityBootstrapper>();
            await using (var db = new FurionIdentityDbContext(database.Options, clock))
            {
                var bootstrapper = CreateBootstrapper(db, logger, directory, timeProvider: clock);
                await bootstrapper.StartAsync(cancellationToken);
            }

            var first = ReadCredentialsFile(path);
            await Assert.That(first.CreatedAtUtc).IsEqualTo(start);

            clock.Advance(TimeSpan.FromHours(25));
            var notice = new FurionIdentityInitialAdminNotice(directory);
            await using (var db = new FurionIdentityDbContext(database.Options, clock))
            {
                var bootstrapper = CreateBootstrapper(db, logger, directory, notice, clock);
                await bootstrapper.StartAsync(cancellationToken);

                var rotated = ReadCredentialsFile(path);
                var user = await db.Users.SingleAsync(cancellationToken);
                await Assert.That(rotated.Password).IsNotEqualTo(first.Password);
                await Assert.That(rotated.CreatedAtUtc).IsEqualTo(start.AddHours(25));
                await Assert.That(s_testHasher.VerifyHashedPassword(user, user.PasswordHash!, rotated.Password)).IsNotEqualTo(PasswordVerificationResult.Failed);
                await Assert.That(s_testHasher.VerifyHashedPassword(user, user.PasswordHash!, first.Password)).IsEqualTo(PasswordVerificationResult.Failed);

                var recorded = notice.Snapshot();
                await Assert.That(recorded).IsNotNull();
                await Assert.That(recorded.Value.Path).IsEqualTo(path);
            }

            await Assert.That(logger.Messages(LogLevel.Warning).Any(message => message.Contains("24", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证静默轮换初始口令吊销令牌并写审计
    /// </summary>
    /// <remarks>
    /// 轮换更新口令散列、递增令牌版本、吊销刷新令牌并写一条已吊销审计。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Rotation_InvalidatesPreviousPasswordAndTokens(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var start = new DateTimeOffset(2026, 11, 19, 0, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(start);
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
            int tokenVersionBefore;
            string previousPassword;
            await using (var db = new FurionIdentityDbContext(database.Options, clock))
            {
                await CreateBootstrapper(db, new RecordingLogger<FurionIdentityBootstrapper>(), directory, timeProvider: clock).StartAsync(cancellationToken);
                var created = await db.Users.SingleAsync(cancellationToken);
                tokenVersionBefore = created.TokenVersion;
                previousPassword = ReadCredentialsFile(path).Password;
            }

            clock.Advance(TimeSpan.FromHours(25));
            await using (var db = new FurionIdentityDbContext(database.Options, clock))
            {
                await CreateBootstrapper(db, new RecordingLogger<FurionIdentityBootstrapper>(), directory, timeProvider: clock).StartAsync(cancellationToken);

                var user = await db.Users.AsNoTracking().SingleAsync(cancellationToken);
                var rotated = ReadCredentialsFile(path);
                await Assert.That(rotated.Password).IsNotEqualTo(previousPassword);
                await Assert.That(user.TokenVersion).IsGreaterThan(tokenVersionBefore).Because("the rotation must revoke tokens that were issued before it.");
                await Assert.That(s_testHasher.VerifyHashedPassword(user, user.PasswordHash!, previousPassword)).IsEqualTo(PasswordVerificationResult.Failed);

                var audits = await db.AuthAudits.AsNoTracking().ToListAsync(cancellationToken);
                var revoked = (await Assert.That(audits).HasSingleItem(entry => entry.Outcome == FurionAuthAuditOutcome.Revoked))!;
                await Assert.That(revoked.UserId).IsEqualTo(user.Id);
            }
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 断言 Windows 凭据文件访问规则已收紧
    /// </summary>
    /// <remarks>
    /// 只允许当前账号、系统账号与管理员组，且已断开继承。
    /// </remarks>
    /// <param name="path">凭据文件路径</param>
    [SupportedOSPlatform("windows")]
    private static async Task AssertWindowsOwnerOnlyDaclAsync(string path)
    {
        var security = new FileInfo(path).GetAccessControl();
        var rules = security
            .GetAccessRules(includeExplicit: true, includeInherited: false, targetType: typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToArray();
        var currentUser = WindowsIdentity.GetCurrent().User;
        SecurityIdentifier[] permitted =
        [
            currentUser!,
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
        ];

        await Assert.That(security.AreAccessRulesProtected).IsTrue().Because("inherited access rules must be removed from the credentials file.");
        await Assert.That(rules).IsNotEmpty();
        await Assert.That(rules).All(rule => rule.AccessControlType == AccessControlType.Allow);

        var identities = rules.Select(rule => (SecurityIdentifier)rule.IdentityReference).ToArray();
        await Assert.That(identities).Contains(currentUser!);
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        await Assert.That(identities.Where(identity => !permitted.Contains(identity)).ToArray()).IsEmpty();

        var ownerRule = rules.Single(rule => (SecurityIdentifier)rule.IdentityReference == currentUser);
        await Assert.That((ownerRule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl).IsTrue();
    }

    /// <summary>
    /// 让凭据文件删除确定失败
    /// </summary>
    /// <param name="directory">插件数据目录</param>
    /// <param name="path">凭据文件路径</param>
    private static void BlockDeletion(string directory, string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
            return;
        }

        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// 解除凭据文件的删除阻塞
    /// </summary>
    /// <param name="directory">插件数据目录</param>
    /// <param name="path">凭据文件路径</param>
    private static void UnblockDeletion(string directory, string path)
    {
        if (OperatingSystem.IsWindows())
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }

            return;
        }

        if (Directory.Exists(directory))
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>
    /// 读取凭据文件
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <returns>凭据内容</returns>
    private static CredentialsFile ReadCredentialsFile(string path)
        => JsonSerializer.Deserialize<CredentialsFile>(File.ReadAllText(path), s_jsonOptions)!;

    /// <summary>
    /// 创建引导器
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="notice">凭据记录器，默认空</param>
    /// <param name="timeProvider">时钟，默认系统时钟</param>
    /// <returns>引导器</returns>
    private static FurionIdentityBootstrapper CreateBootstrapper(
        FurionIdentityDbContext db,
        ILogger<FurionIdentityBootstrapper> logger,
        string dataPath,
        FurionIdentityInitialAdminNotice? notice = null,
        TimeProvider? timeProvider = null)
        => new(db, new FurionIdentitySettings(new FurionIdentityOptions()), logger, s_testHasher, dataPath, new TestEnvironment(Environments.Development), notice, timeProvider);

    /// <summary>
    /// 创建临时目录
    /// </summary>
    /// <returns>目录路径</returns>
    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-initial-credentials-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 删除临时目录
    /// </summary>
    /// <param name="directory">目录路径</param>
    private static void DeleteDirectory(string directory)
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
    /// 创建内存 SQLite 库并建表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>连接句柄与上下文选项</returns>
    private static async Task<MemoryDatabase> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        await using var db = new FurionIdentityDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);
        return new MemoryDatabase(connection, options);
    }

    /// <summary>
    /// 凭据文件结构
    /// </summary>
    /// <param name="Username">用户名</param>
    /// <param name="Password">口令</param>
    /// <param name="CreatedAtUtc">生成时间</param>
    private sealed record CredentialsFile(string Username, string Password, DateTimeOffset CreatedAtUtc);

    /// <summary>
    /// 日志条目
    /// </summary>
    /// <param name="Level">日志级别</param>
    /// <param name="Message">日志文本</param>
    private sealed record LogEntry(LogLevel Level, string Message);

    /// <summary>
    /// 记录全部日志的日志器
    /// </summary>
    /// <typeparam name="TCategoryName">日志分类类型</typeparam>
    private sealed class RecordingLogger<TCategoryName> : ILogger<TCategoryName>
    {
        /// <summary>
        /// 日志条目
        /// </summary>
        public List<LogEntry> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add(new LogEntry(logLevel, formatter(state, exception)));

        /// <summary>
        /// 按级别取日志文本
        /// </summary>
        /// <param name="logLevel">日志级别</param>
        /// <returns>匹配的日志文本清单</returns>
        public string[] Messages(LogLevel logLevel)
            => Entries.Where(entry => entry.Level == logLevel).Select(entry => entry.Message).ToArray();
    }

    /// <summary>
    /// 内存库句柄
    /// </summary>
    /// <param name="Connection">SQLite 内存连接</param>
    /// <param name="Options">上下文选项</param>
    private sealed record MemoryDatabase(SqliteConnection Connection, DbContextOptions<FurionIdentityDbContext> Options) : IAsyncDisposable
    {
        /// <inheritdoc />
        public async ValueTask DisposeAsync() => await Connection.DisposeAsync();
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
