// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Furion.Identity.Tests;

/// <summary>
/// 初始管理员的生成与复用测试
/// </summary>
/// <remarks>
/// 库内没有用户时生成固定用户名 furion 与随机口令，凭据写入插件数据目录。
/// 凭据文件存在而库被重建时按文件口令重建账号，不打印口令。
/// 非开发环境未开启 <see cref="FurionIdentityOptions.SeedInitialAdmin" /> 时不建号也不提升既有账号。
/// </remarks>
public sealed class FurionIdentityInitialAdminTests
{
    /// <summary>
    /// 测试用口令哈希器
    /// </summary>
    private static readonly PasswordHasher<FurionIdentityUser> s_testHasher = new();

    /// <summary>
    /// 凭据文件的序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// 验证空库首次启动生成管理员且不打印口令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_EmptyDatabase_CreatesAdminWithoutPrintingPassword(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            var logger = new CapturingLogger();
            var notice = new FurionIdentityInitialAdminNotice(directory);
            var bootstrapper = CreateBootstrapper(db, logger, directory, notice);

            await bootstrapper.StartAsync(cancellationToken);

            var user = await db.Users.SingleAsync(cancellationToken);
            await Assert.That(user.Username).IsEqualTo(FurionIdentityBootstrapper.InitialAdminUserName);
            var credentialsPath = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
            await Assert.That(File.Exists(credentialsPath)).IsTrue();
            var credentials = JsonSerializer.Deserialize<Credentials>(await File.ReadAllTextAsync(credentialsPath, cancellationToken), s_jsonOptions)!;
            await Assert.That(credentials.Username).IsEqualTo(FurionIdentityBootstrapper.InitialAdminUserName);
            await Assert.That(s_testHasher.VerifyHashedPassword(user, user.PasswordHash!, credentials.Password)).IsNotEqualTo(PasswordVerificationResult.Failed);
            await Assert.That(logger.Messages).DoesNotContain(message => message.Contains(credentials.Password, StringComparison.Ordinal));
            var recorded = notice.Snapshot();
            await Assert.That(recorded).IsNotNull();
            await Assert.That(recorded.Value.UserName).IsEqualTo(FurionIdentityBootstrapper.InitialAdminUserName);
            await Assert.That(recorded.Value.Path).IsEqualTo(credentialsPath);
            await Assert.That(await File.ReadAllTextAsync(credentialsPath, cancellationToken)).DoesNotContain("\\u");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证初始管理员被标记为必须先修改口令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_EmptyDatabase_SeedsAdminRequiringPasswordChange(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            await CreateBootstrapper(db, new CapturingLogger(), directory).StartAsync(cancellationToken);

            var user = await db.Users.SingleAsync(cancellationToken);
            await Assert.That(user.MustChangePassword).IsTrue()
                .Because("the initial administrator must change the generated password before management access.");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证启动通知只在生成后返回凭据行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartupNoticeProvider_ReturnsCredentialsOnlyAfterGeneration(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var directory = CreateTempDirectory();
        try
        {
            var notice = new FurionIdentityInitialAdminNotice(directory);
            var provider = new FurionIdentityStartupNoticeProvider(notice);
            await Assert.That(provider.GetStartupNotices()).IsEmpty();

            await using var db = new FurionIdentityDbContext(database.Options);
            var bootstrapper = CreateBootstrapper(db, new CapturingLogger(), directory, notice);
            await bootstrapper.StartAsync(cancellationToken);

            var lines = provider.GetStartupNotices().ToArray();
            var credentials = JsonSerializer.Deserialize<Credentials>(await File.ReadAllTextAsync(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName), cancellationToken), s_jsonOptions)!;
            await Assert.That(lines).Count().IsEqualTo(2);
            await Assert.That(lines[0]).Contains(FurionIdentityBootstrapper.InitialAdminUserName);
            await Assert.That(lines[0]).DoesNotContain(credentials.Password);
            await Assert.That(lines[1]).Contains("initial-admin.json");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证初始管理员删除凭据文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteFor_InitialAdmin_RemovesCredentialsFile(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            var notice = new FurionIdentityInitialAdminNotice(directory);
            var bootstrapper = CreateBootstrapper(db, new CapturingLogger(), directory, notice);
            await bootstrapper.StartAsync(cancellationToken);
            var credentialsPath = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
            await Assert.That(File.Exists(credentialsPath)).IsTrue();

            notice.DeleteFor(FurionIdentityBootstrapper.InitialAdminUserName);

            await Assert.That(File.Exists(credentialsPath)).IsFalse();
            await Assert.That(notice.Snapshot()).IsNull();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证已有用户但没有管理员时创建管理员
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ExistingUserWithoutAdmin_RepairsAdministrator(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        db.Users.Add(new FurionIdentityUser { Username = "existing", PasswordHash = "x", IsEnabled = true });
        await db.SaveChangesAsync(cancellationToken);
        var directory = CreateTempDirectory();
        try
        {
            var logger = new CapturingLogger();
            var bootstrapper = CreateBootstrapper(db, logger, directory);

            await bootstrapper.StartAsync(cancellationToken);

            var admin = await db.Users.SingleAsync(candidate => candidate.Username == FurionIdentityBootstrapper.InitialAdminUserName, cancellationToken);
            var adminRole = await db.Roles.SingleAsync(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName, cancellationToken);
            await Assert.That(await db.UserRoles.AnyAsync(link => link.UserId == admin.Id && link.RoleId == adminRole.Id, cancellationToken)).IsTrue();
            await Assert.That(File.Exists(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName))).IsTrue();
            await Assert.That(logger.Messages).Contains(message => message.Contains("repaired initial administrator", StringComparison.OrdinalIgnoreCase));
            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(2);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证用户角色保存中断后重启补齐管理员
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_InterruptedBetweenUserAndRoleSave_RepairsAdminOnRestart(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var directory = CreateTempDirectory();
        try
        {
            var interruptedOptions = new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite(database.Connection)
                .AddInterceptors(new InterruptOnUserRoleSaveInterceptor())
                .Options;
            await using (var interrupted = new FurionIdentityDbContext(interruptedOptions))
            {
                var bootstrapper = CreateBootstrapper(interrupted, new CapturingLogger(), directory);

                await Assert.That(() => bootstrapper.StartAsync(cancellationToken)).ThrowsExactly<InvalidOperationException>();
            }

            await using (var restarted = new FurionIdentityDbContext(database.Options))
            {
                await CreateBootstrapper(restarted, new CapturingLogger(), directory).StartAsync(cancellationToken);

                var admin = await restarted.Users.SingleAsync(candidate => candidate.Username == FurionIdentityBootstrapper.InitialAdminUserName, cancellationToken);
                var adminRole = await restarted.Roles.SingleAsync(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName, cancellationToken);
                await Assert.That(await restarted.UserRoles.AnyAsync(link => link.UserId == admin.Id && link.RoleId == adminRole.Id, cancellationToken)).IsTrue();
                await Assert.That(await restarted.Users.CountAsync(cancellationToken)).IsEqualTo(1);
                await Assert.That(File.Exists(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName))).IsTrue();
            }
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证管理员缺角色关系时重启补齐成员关系
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_BrokenAdministratorWithoutRole_RepairsOnRestart(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var directory = CreateTempDirectory();
        try
        {
            const string password = "Repair-Password-2026!";
            await File.WriteAllTextAsync(
                Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName),
                $$"""{"username":"furion","password":"{{password}}"}""",
                cancellationToken);
            int userId;
            await using (var broken = new FurionIdentityDbContext(database.Options))
            {
                var role = new FurionIdentityRole { Name = FurionIdentityBootstrapper.BuiltInAdminRoleName, Description = "Built-in administrator" };
                var user = new FurionIdentityUser { Username = FurionIdentityBootstrapper.InitialAdminUserName, IsEnabled = true };
                user.PasswordHash = s_testHasher.HashPassword(user, password);
                broken.Roles.Add(role);
                broken.Users.Add(user);
                await broken.SaveChangesAsync(cancellationToken);
                userId = user.Id;
            }

            await using (var restarted = new FurionIdentityDbContext(database.Options))
            {
                await CreateBootstrapper(restarted, new CapturingLogger(), directory).StartAsync(cancellationToken);

                var adminRole = await restarted.Roles.SingleAsync(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName, cancellationToken);
                await Assert.That(await restarted.UserRoles.AnyAsync(link => link.UserId == userId && link.RoleId == adminRole.Id, cancellationToken)).IsTrue();
                var admin = await restarted.Users.SingleAsync(candidate => candidate.Id == userId, cancellationToken);
                await Assert.That(s_testHasher.VerifyHashedPassword(admin, admin.PasswordHash!, password)).IsNotEqualTo(PasswordVerificationResult.Failed);
                await Assert.That(await restarted.Users.CountAsync(cancellationToken)).IsEqualTo(1);
            }
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证库为空时按凭据文件口令重建且不打印口令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ExistingCredentialsFile_RecreatesAdminWithoutPrintingPassword(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        var directory = CreateTempDirectory();
        try
        {
            const string password = "Reused-Password-2026!";
            await File.WriteAllTextAsync(
                Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName),
                $$"""{"username":"furion","password":"{{password}}"}""",
                cancellationToken);
            await using var db = new FurionIdentityDbContext(database.Options);
            var logger = new CapturingLogger();
            var notice = new FurionIdentityInitialAdminNotice(directory);
            var bootstrapper = CreateBootstrapper(db, logger, directory, notice);

            await bootstrapper.StartAsync(cancellationToken);

            var user = await db.Users.SingleAsync(cancellationToken);
            await Assert.That(user.Username).IsEqualTo(FurionIdentityBootstrapper.InitialAdminUserName);
            await Assert.That(s_testHasher.VerifyHashedPassword(user, user.PasswordHash!, password)).IsNotEqualTo(PasswordVerificationResult.Failed);
            await Assert.That(logger.Messages).DoesNotContain(message => message.Contains(password, StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证凭据文件损坏时拒绝启动
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_CorruptCredentialsFile_Throws(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName), "not-json", cancellationToken);
            var bootstrapper = CreateBootstrapper(db, new CapturingLogger(), directory);

            await Assert.That(() => bootstrapper.StartAsync(cancellationToken)).ThrowsExactly<InvalidOperationException>();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 创建引导器
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="notice">启动时生成的凭据记录，默认空</param>
    /// <param name="environment">宿主环境，默认开发环境</param>
    /// <param name="options">插件选项，默认空</param>
    /// <returns>引导器</returns>
    private static FurionIdentityBootstrapper CreateBootstrapper(FurionIdentityDbContext db, CapturingLogger logger, string dataPath, FurionIdentityInitialAdminNotice? notice = null, IHostEnvironment? environment = null, FurionIdentityOptions? options = null)
        => new(db, new FurionIdentitySettings(options ?? new FurionIdentityOptions()), logger, s_testHasher, dataPath, environment ?? new TestEnvironment(Environments.Development), notice);

    /// <summary>
    /// 创建临时目录
    /// </summary>
    /// <returns>目录路径</returns>
    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-initial-admin-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 删除临时目录，失败时忽略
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
    private sealed record Credentials(string Username, string Password);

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
    /// 保存用户角色关系时抛出异常
    /// </summary>
    private sealed class InterruptOnUserRoleSaveInterceptor : SaveChangesInterceptor
    {
        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is { } context
                && context.ChangeTracker.Entries<FurionIdentityUserRole>().Any(static entry => entry.State == EntityState.Added))
            {
                throw new InvalidOperationException("Simulated crash between the user save and the user-role save.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    /// <summary>
    /// 记录全部日志的日志器
    /// </summary>
    private sealed class CapturingLogger : ILogger<FurionIdentityBootstrapper>
    {
        /// <summary>
        /// 日志文本
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    /// <summary>
    /// 验证非开发环境空库不建号也不写凭据
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ProductionEmptyDatabase_SkipsInitialAdmin(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            var logger = new CapturingLogger();
            var bootstrapper = CreateBootstrapper(db, logger, directory, environment: new TestEnvironment(Environments.Production));

            await bootstrapper.StartAsync(cancellationToken);

            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
            await Assert.That(File.Exists(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName))).IsFalse();
            await Assert.That(logger.Messages).Contains(message => message.Contains("SeedInitialAdmin", StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证显式开启后才在非开发环境建号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ProductionWithSeedEnabled_CreatesAdmin(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            var options = new FurionIdentityOptions { SeedInitialAdmin = true };
            var bootstrapper = CreateBootstrapper(db, new CapturingLogger(), directory, environment: new TestEnvironment(Environments.Production), options: options);

            await bootstrapper.StartAsync(cancellationToken);

            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(1);
            await Assert.That(File.Exists(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName))).IsTrue();
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证生产环境有用户无管理员时不自动建号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ProductionUsersWithoutAdmin_DoesNotAutoProvision(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            db.Users.Add(new FurionIdentityUser
            {
                Username = "regular",
                NormalizedUsername = "REGULAR",
                DisplayName = "Regular",
                Email = "regular@example.com",
                IsEnabled = true
            });
            await db.SaveChangesAsync(cancellationToken);

            var logger = new CapturingLogger();
            var bootstrapper = CreateBootstrapper(db, logger, directory, environment: new TestEnvironment(Environments.Production));
            await bootstrapper.StartAsync(cancellationToken);

            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(1);
            await Assert.That(await db.Users.AnyAsync(candidate => candidate.Username == FurionIdentityBootstrapper.InitialAdminUserName, cancellationToken)).IsFalse();
            await Assert.That(File.Exists(Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName))).IsFalse();
            await Assert.That(logger.Messages).Contains(message => message.Contains("SeedInitialAdmin", StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证生产环境未开启 <see cref="FurionIdentityOptions.SeedInitialAdmin" /> 时不提升既有账号
    /// </summary>
    /// <remarks>
    /// 凭据文件通过口令核对也不提升该账号。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ProductionExistingAccountWithCredentialsFile_DoesNotGrantAdminWithoutSeed(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            const string password = "Regular-Password-2026!";
            var user = new FurionIdentityUser
            {
                Username = "regular",
                NormalizedUsername = "REGULAR",
                DisplayName = "Regular",
                Email = "regular@example.com",
                IsEnabled = true
            };
            user.PasswordHash = s_testHasher.HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken);
            await WriteCredentialsAsync(directory, "regular", password, cancellationToken);

            var logger = new CapturingLogger();
            var bootstrapper = CreateBootstrapper(db, logger, directory, environment: new TestEnvironment(Environments.Production));
            await bootstrapper.StartAsync(cancellationToken);

            await Assert.That(await HasAdminRoleAsync(db, user.Id, cancellationToken)).IsFalse().Because("a credentials file must not promote an existing account to administrator in production");
            await Assert.That(logger.Messages).Contains(message => message.Contains("SeedInitialAdmin", StringComparison.Ordinal));
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证显式开启 <see cref="FurionIdentityOptions.SeedInitialAdmin" /> 时既有账号获得管理员角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ProductionExistingAccountWithCredentialsFile_WithSeed_RepairsAdministrator(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            const string password = "Regular-Password-2026!";
            var user = new FurionIdentityUser
            {
                Username = "regular",
                NormalizedUsername = "REGULAR",
                DisplayName = "Regular",
                Email = "regular@example.com",
                IsEnabled = true
            };
            user.PasswordHash = s_testHasher.HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken);
            await WriteCredentialsAsync(directory, "regular", password, cancellationToken);

            var options = new FurionIdentityOptions { SeedInitialAdmin = true };
            var bootstrapper = CreateBootstrapper(db, new CapturingLogger(), directory, environment: new TestEnvironment(Environments.Production), options: options);
            await bootstrapper.StartAsync(cancellationToken);

            await Assert.That(await HasAdminRoleAsync(db, user.Id, cancellationToken)).IsTrue().Because("an explicit SeedInitialAdmin run repairs the administrator from the credentials file");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 写入一次性凭据文件
    /// </summary>
    /// <param name="directory">数据目录</param>
    /// <param name="username">用户名</param>
    /// <param name="password">明文口令</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static Task WriteCredentialsAsync(string directory, string username, string password, CancellationToken cancellationToken)
        => File.WriteAllTextAsync(
            Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName),
            $$"""{"username":"{{username}}","password":"{{password}}","createdAtUtc":"{{DateTimeOffset.UtcNow:O}}"}""",
            cancellationToken);

    /// <summary>
    /// 判断账号是否持有内置管理员角色
    /// </summary>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="userId">账号标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>持有内置管理员角色时为真</returns>
    private static Task<bool> HasAdminRoleAsync(FurionIdentityDbContext db, int userId, CancellationToken cancellationToken)
        => (from link in db.UserRoles
            join role in db.Roles on link.RoleId equals role.Id
            where link.UserId == userId && role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName
            select link.UserId).AnyAsync(cancellationToken);

    /// <summary>
    /// 验证重启后仍能删除一次性凭据文件
    /// </summary>
    /// <remarks>
    /// 新进程按数据目录里的凭据文件核对用户名。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteFor_AfterRestart_RemovesCredentialsFile(CancellationToken cancellationToken)
    {
        await using var database = await CreateDatabaseAsync(cancellationToken);
        await using var db = new FurionIdentityDbContext(database.Options);
        var directory = CreateTempDirectory();
        try
        {
            var bootstrapper = CreateBootstrapper(db, new CapturingLogger(), directory);
            await bootstrapper.StartAsync(cancellationToken);
            var credentialsPath = Path.Combine(directory, FurionIdentityBootstrapper.InitialAdminFileName);
            await Assert.That(File.Exists(credentialsPath)).IsTrue();

            var restarted = new FurionIdentityInitialAdminNotice(directory);
            restarted.DeleteFor("another-user");
            await Assert.That(File.Exists(credentialsPath)).IsTrue();

            restarted.DeleteFor(FurionIdentityBootstrapper.InitialAdminUserName);
            await Assert.That(File.Exists(credentialsPath)).IsFalse();
        }
        finally
        {
            DeleteDirectory(directory);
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
