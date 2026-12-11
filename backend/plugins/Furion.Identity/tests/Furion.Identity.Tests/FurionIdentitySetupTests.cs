// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace Furion.Identity.Tests;

/// <summary>
/// 首次管理员初始化服务的测试
/// </summary>
/// <remarks>
/// 覆盖初始化状态、令牌校验与管理员创建。
/// </remarks>
public sealed class FurionIdentitySetupTests
{
    /// <summary>
    /// 测试起始时刻，协调世界时
    /// </summary>
    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// 令牌文件序列化选项，取 Web 默认值
    /// </summary>
    private static readonly JsonSerializerOptions s_tokenJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// 口令哈希器
    /// </summary>
    private static readonly PasswordHasher<FurionIdentityUser> s_hasher = new();

    /// <summary>
    /// 初始化管理员用户名
    /// </summary>
    private const string AdminUsername = "setup-admin";

    /// <summary>
    /// 合法口令
    /// </summary>
    private const string ValidPassword = "Passw0rd!2026";

    /// <summary>
    /// 验证空库状态需要初始化并写入可读的受限令牌文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_EmptyDatabase_ReportsSetupRequiredAndWritesTokenFile(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);

        var status = await service.GetStatusAsync(cancellationToken);

        await Assert.That(status.Initialized).IsFalse();
        await Assert.That(status.SetupRequired).IsTrue();
        await Assert.That(status.SetupAvailable).IsTrue();
        await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(fixture.TokenPath)).IsTrue();
        await Assert.That(File.Exists(fixture.TokenPath + ".tmp")).IsFalse().Because("the token must be renamed into place instead of left as a temporary file.");
        await AssertTokenFileIsRestrictedAsync(fixture.TokenPath);

        var raw = await File.ReadAllTextAsync(fixture.TokenPath, cancellationToken);
        await Assert.That(raw).Contains("\"token\"");
        await Assert.That(raw).Contains("\"createdAtUtc\"");
        await Assert.That(raw).DoesNotContain("\"Token\"");
        await Assert.That(raw).DoesNotContain("\"CreatedAtUtc\"");

        var tokenFile = fixture.ReadTokenFile();
        await Assert.That(tokenFile.CreatedAtUtc).IsEqualTo(s_start);
        await Assert.That(tokenFile.Token.Length).IsEqualTo(43).Because("a 32 byte random token is 43 URL-safe base64 characters.");
        await Assert.That(tokenFile.Token.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')).IsTrue();
    }

    /// <summary>
    /// 验证重复读取状态复用同一枚令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_CalledAgain_ReusesSameTokenFile(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = await service.GetStatusAsync(cancellationToken);
        var first = fixture.ReadTokenFile();

        var status = await service.GetStatusAsync(cancellationToken);

        await Assert.That(status.SetupAvailable).IsTrue();
        var second = fixture.ReadTokenFile();
        await Assert.That(second.Token).IsEqualTo(first.Token);
        await Assert.That(second.CreatedAtUtc).IsEqualTo(first.CreatedAtUtc);
    }

    /// <summary>
    /// 验证令牌文件损坏时重新生成可读令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_CorruptTokenFile_RegeneratesToken(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = Directory.CreateDirectory(fixture.DataPath);
        await File.WriteAllTextAsync(fixture.TokenPath, "not-json", cancellationToken);

        var status = await service.GetStatusAsync(cancellationToken);

        await Assert.That(status.SetupAvailable).IsTrue().Because("a corrupt token file must be replaced instead of disabling setup.");
        var raw = await File.ReadAllTextAsync(fixture.TokenPath, cancellationToken);
        await Assert.That(raw).DoesNotContain("not-json");
        await Assert.That(raw).Contains("\"token\"");
        await Assert.That(fixture.ReadTokenFile().Token.Length).IsEqualTo(43);
    }

    /// <summary>
    /// 验证身份库已有用户时状态报告已完成并删除令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_ExistingUser_ReportsInitializedAndDeletesTokenFile(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        await fixture.SeedUserAsync("existing-user", cancellationToken);
        fixture.WriteTokenFile("stale-setup-token", DateTimeOffset.UtcNow);
        await using var db = fixture.CreateContext();
        var service = fixture.CreateService(db);

        var status = await service.GetStatusAsync(cancellationToken);

        await Assert.That(status.Initialized).IsTrue();
        await Assert.That(status.SetupRequired).IsFalse();
        await Assert.That(status.SetupAvailable).IsFalse();
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse().Because("an initialized identity database must not keep a setup token.");

        var repeated = await service.GetStatusAsync(cancellationToken);
        await Assert.That(repeated.Initialized).IsTrue();
        await Assert.That(repeated.SetupAvailable).IsFalse();
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
    }

    /// <summary>
    /// 验证令牌文件无法写入时状态报告初始化不可用
    /// </summary>
    /// <remarks>
    /// 数据目录位置已经被一个普通文件占用，令牌文件必然写不进去。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_WhenTokenCannotBeWritten_ReportsSetupUnavailable(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture("blocked-data");
        await File.WriteAllTextAsync(fixture.DataPath, "not a directory", cancellationToken);
        await using var db = fixture.CreateContext();
        var logger = new RecordingLogger();
        var service = fixture.CreateService(db, logger: logger);

        var status = await service.GetStatusAsync(cancellationToken);

        await Assert.That(status.Initialized).IsFalse();
        await Assert.That(status.SetupRequired).IsTrue();
        await Assert.That(status.SetupAvailable).IsFalse();
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
        await Assert.That(logger.Entries.Any(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("could not be written", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证用状态返回的令牌初始化出启用且持有通配权限管理员角色的用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_WithStatusToken_CreatesEnabledAdminWithWildcardRole(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        var status = await service.GetStatusAsync(cancellationToken);
        await Assert.That(status.SetupAvailable).IsTrue();
        var token = fixture.ReadTokenFile().Token;

        var result = await service.InitializeAsync(token, AdminUsername, "Setup Administrator", ValidPassword, cancellationToken);

        await Assert.That(result.Username).IsEqualTo(AdminUsername);
        await Assert.That(result.UserId).IsGreaterThan(0);
        var user = await db.Users.AsNoTracking().SingleAsync(cancellationToken);
        await Assert.That(user.Id).IsEqualTo(result.UserId);
        await Assert.That(user.Username).IsEqualTo(AdminUsername);
        await Assert.That(user.DisplayName).IsEqualTo("Setup Administrator");
        await Assert.That(user.IsEnabled).IsTrue();
        await Assert.That(user.MustChangePassword).IsFalse().Because("interactive setup must not force a password change on the new administrator.");
        await Assert.That(s_hasher.VerifyHashedPassword(user, user.PasswordHash, ValidPassword)).IsNotEqualTo(PasswordVerificationResult.Failed);

        var adminRoleId = await db.Roles.AsNoTracking()
            .Where(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName)
            .Select(role => role.Id)
            .SingleAsync(cancellationToken);
        await Assert.That(await db.UserRoles.AsNoTracking().AnyAsync(link => link.UserId == result.UserId && link.RoleId == adminRoleId && link.TenantId == string.Empty, cancellationToken)).IsTrue();
        await Assert.That(await db.RolePermissions.AsNoTracking().AnyAsync(link => link.RoleId == adminRoleId && link.Permission == FurionIdentityAuthenticationGate.WildcardPermission, cancellationToken)).IsTrue();

        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse().Because("the setup token must be removed once initialization succeeds.");
        await Assert.That(File.Exists(Path.Combine(fixture.DataPath, FurionIdentityBootstrapper.BootstrapLockFileName))).IsTrue().Because("the setup lock file must stay on disk; releasing the stream is enough for the next start.");
        var after = await service.GetStatusAsync(cancellationToken);
        await Assert.That(after.Initialized).IsTrue();
        await Assert.That(after.SetupRequired).IsFalse();
        await Assert.That(after.SetupAvailable).IsFalse();
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
    }

    /// <summary>
    /// 验证显示名为空白时回落到用户名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_BlankDisplayName_FallsBackToUsername(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = await service.GetStatusAsync(cancellationToken);
        var token = fixture.ReadTokenFile().Token;

        _ = await service.InitializeAsync(token, AdminUsername, "   ", ValidPassword, cancellationToken);

        var user = await db.Users.AsNoTracking().SingleAsync(cancellationToken);
        await Assert.That(user.DisplayName).IsEqualTo(AdminUsername);
    }

    /// <summary>
    /// 验证错误令牌被拒且令牌文件保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_WrongToken_ThrowsTokenInvalidAndKeepsTokenFile(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = await service.GetStatusAsync(cancellationToken);
        var token = fixture.ReadTokenFile().Token;

        var exception = (await Assert.That(() => service.InitializeAsync("wrong-token", AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("setup.token_invalid");
        await Assert.That(fixture.ReadTokenFile().Token).IsEqualTo(token).Because("a failed token comparison must not rotate the stored token.");
        await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(Path.Combine(fixture.DataPath, FurionIdentityBootstrapper.BootstrapLockFileName))).IsTrue().Because("the setup lock file stays on disk after the lock is released.");
    }

    /// <summary>
    /// 验证超过 24 小时的令牌无效且不创建用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_ExpiredToken_ThrowsTokenInvalid(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        string token;
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);
            _ = await service.GetStatusAsync(cancellationToken);
            token = fixture.ReadTokenFile().Token;
        }

        clock.Advance(TimeSpan.FromHours(25));
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);

            var exception = (await Assert.That(() => service.InitializeAsync(token, AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

            await Assert.That(exception.Code).IsEqualTo("setup.token_invalid");
            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        }
    }

    /// <summary>
    /// 验证过期令牌在状态查询时被新令牌替换
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_ExpiredToken_GeneratesNewToken(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        string token;
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);
            _ = await service.GetStatusAsync(cancellationToken);
            token = fixture.ReadTokenFile().Token;
        }

        clock.Advance(TimeSpan.FromHours(25));
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);

            var status = await service.GetStatusAsync(cancellationToken);

            await Assert.That(status.SetupAvailable).IsTrue();
            var rotated = fixture.ReadTokenFile();
            await Assert.That(rotated.Token).IsNotEqualTo(token).Because("an expired setup token must be replaced instead of reused.");
            await Assert.That(rotated.CreatedAtUtc).IsEqualTo(s_start.AddHours(25));
        }
    }

    /// <summary>
    /// 验证身份库已有用户时初始化被拒且不创建第二个用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_ExistingUser_ThrowsCompletedWithoutSecondUser(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        await fixture.SeedUserAsync("existing-user", cancellationToken);
        fixture.WriteTokenFile("valid-setup-token", DateTimeOffset.UtcNow);
        await using var db = fixture.CreateContext();
        var service = fixture.CreateService(db);

        var exception = (await Assert.That(() => service.InitializeAsync("valid-setup-token", AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("setup.completed");
        await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(1);
        await Assert.That(await db.Users.AnyAsync(user => user.Username == AdminUsername, cancellationToken)).IsFalse();
        await Assert.That(File.Exists(fixture.TokenPath)).IsTrue().Because("a rejected initialization must not consume the token.");
    }

    /// <summary>
    /// 验证没有令牌文件时初始化按令牌无效拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_WithoutTokenFile_ThrowsTokenInvalid(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);

        var exception = (await Assert.That(() => service.InitializeAsync("any-token", AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("setup.token_invalid");
        await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
        await Assert.That(File.Exists(Path.Combine(fixture.DataPath, FurionIdentityBootstrapper.BootstrapLockFileName))).IsTrue().Because("the setup lock file stays on disk after the lock is released.");
    }

    /// <summary>
    /// 验证空或超长令牌在取得初始化锁之前就被令牌守卫拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_BlankToken_ThrowsTokenInvalid(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        await using var db = fixture.CreateContext();
        var service = fixture.CreateService(db);

        var nullToken = (await Assert.That(() => service.InitializeAsync(null!, AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(nullToken.Code).IsEqualTo("setup.token_invalid");
        var emptyToken = (await Assert.That(() => service.InitializeAsync(string.Empty, AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(emptyToken.Code).IsEqualTo("setup.token_invalid");
        var blankToken = (await Assert.That(() => service.InitializeAsync("   ", AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(blankToken.Code).IsEqualTo("setup.token_invalid");
        var oversizedToken = (await Assert.That(() => service.InitializeAsync(new string('a', 513), AdminUsername, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(oversizedToken.Code).IsEqualTo("setup.token_invalid");
        await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
    }

    /// <summary>
    /// 验证空用户名或口令在取得初始化锁之前就被用户校验守卫拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_BlankCredentials_ThrowUserValidation(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        await using var db = fixture.CreateContext();
        var service = fixture.CreateService(db);

        var nullUsername = (await Assert.That(() => service.InitializeAsync("some-token", null!, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(nullUsername.Code).IsEqualTo("user.validation_failed");
        var blankUsername = (await Assert.That(() => service.InitializeAsync("some-token", "   ", string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(blankUsername.Code).IsEqualTo("user.validation_failed");
        var nullPassword = (await Assert.That(() => service.InitializeAsync("some-token", AdminUsername, string.Empty, null!, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(nullPassword.Code).IsEqualTo("user.validation_failed");
        var blankPassword = (await Assert.That(() => service.InitializeAsync("some-token", AdminUsername, string.Empty, "   ", cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(blankPassword.Code).IsEqualTo("user.validation_failed");
        await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
    }

    /// <summary>
    /// 验证口令不满足策略时映射到既有错误码并回滚已写入的角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_WeakPassword_ThrowsPasswordPolicyAndRollsBack(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = await service.GetStatusAsync(cancellationToken);
        var token = fixture.ReadTokenFile().Token;

        var exception = (await Assert.That(() => service.InitializeAsync(token, AdminUsername, string.Empty, "short", cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.password_policy");
        await using var verifyDb = fixture.CreateContext(clock);
        await Assert.That(await verifyDb.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(await verifyDb.Roles.CountAsync(cancellationToken)).IsEqualTo(0).Because("the administrator role created inside the aborted transaction must be rolled back.");
        await Assert.That(await verifyDb.RolePermissions.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(fixture.TokenPath)).IsTrue().Because("a failed initialization must keep the token so the operator can retry.");
    }

    /// <summary>
    /// 验证用户名不满足用户校验器时映射到既有错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_InvalidUsername_ThrowsUserValidation(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = await service.GetStatusAsync(cancellationToken);
        var token = fixture.ReadTokenFile().Token;

        var exception = (await Assert.That(() => service.InitializeAsync(token, "bad name", string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.validation_failed");
        await using var verifyDb = fixture.CreateContext(clock);
        await Assert.That(await verifyDb.Users.CountAsync(cancellationToken)).IsEqualTo(0);
    }

    /// <summary>
    /// 验证超过登录入口长度上限的用户名在建号前被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_UsernameLongerThanLoginLimit_IsRejected(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        await using var db = fixture.CreateContext(clock);
        var service = fixture.CreateService(db, clock);
        _ = await service.GetStatusAsync(cancellationToken);
        var token = fixture.ReadTokenFile().Token;
        var username = new string('a', 33);

        var exception = (await Assert.That(() => service.InitializeAsync(token, username, string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.validation_failed");
        await using var verifyDb = fixture.CreateContext(clock);
        await Assert.That(await verifyDb.Users.CountAsync(cancellationToken)).IsEqualTo(0);
        await Assert.That(File.Exists(fixture.TokenPath)).IsTrue().Because("a rejected username must keep the one-time setup token for a retry");
    }

    /// <summary>
    /// 验证口令策略失败后可以用同一令牌重试成功
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_AfterPasswordPolicyFailure_RetryWithSameTokenSucceeds(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        string token;
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);
            _ = await service.GetStatusAsync(cancellationToken);
            token = fixture.ReadTokenFile().Token;
            _ = await Assert.That(() => service.InitializeAsync(token, AdminUsername, string.Empty, "short", cancellationToken)).ThrowsExactly<FurionIdentityException>();
        }

        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);

            var result = await service.InitializeAsync(token, AdminUsername, string.Empty, ValidPassword, cancellationToken);

            await Assert.That(result.Username).IsEqualTo(AdminUsername);
            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(1);
            await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
        }
    }

    /// <summary>
    /// 验证初始化成功后同一枚一次性令牌不可再次使用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_AfterSuccess_RejectsSameTokenAndKeepsSingleUser(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        string token;
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);
            _ = await service.GetStatusAsync(cancellationToken);
            token = fixture.ReadTokenFile().Token;
            _ = await service.InitializeAsync(token, AdminUsername, string.Empty, ValidPassword, cancellationToken);
        }

        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock);

            var exception = (await Assert.That(() => service.InitializeAsync(token, "second-admin", string.Empty, ValidPassword, cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

            await Assert.That(exception.Code).IsEqualTo("setup.completed").Because("the first administrator already exists, so repeated initialization must be rejected as completed.");
            await Assert.That(await db.Users.CountAsync(cancellationToken)).IsEqualTo(1);
        }
    }

    /// <summary>
    /// 验证同一令牌并发初始化只有一个成功且只留下一个用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_ConcurrentSameToken_OnlyOneSucceedsAndOneUserExists(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        string token;
        await using (var db = fixture.CreateContext())
        {
            var service = fixture.CreateService(db);
            _ = await service.GetStatusAsync(cancellationToken);
            token = fixture.ReadTokenFile().Token;
        }

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = new Task<SetupAttempt>[2];
        for (var index = 0; index < attempts.Length; index++)
        {
            attempts[index] = Task.Run(async () =>
            {
                await gate.Task;
                await using var db = fixture.CreateContext();
                var service = fixture.CreateService(db);
                return await AttemptInitializeAsync(service, token, AdminUsername, cancellationToken);
            }, cancellationToken);
        }

        gate.SetResult();
        var results = await Task.WhenAll(attempts);

        var winners = results.Where(static result => result.Succeeded).ToArray();
        var losers = results.Where(static result => !result.Succeeded).ToArray();
        await Assert.That(winners).Count().IsEqualTo(1).Because("the setup lock must serialize the two initializations.");
        await Assert.That(losers).Count().IsEqualTo(1);
        await Assert.That(losers[0].ErrorCode is "setup.token_invalid" or "setup.completed" or "setup.concurrent").IsTrue()
            .Because($"the losing initialization must fail with a documented setup code, but reported '{losers[0].ErrorCode}'.");

        await using var verifyDb = fixture.CreateContext();
        await Assert.That(await verifyDb.Users.CountAsync(cancellationToken)).IsEqualTo(1).Because("concurrent setup must never create a second administrator.");
        await Assert.That(await verifyDb.Roles.CountAsync(cancellationToken)).IsEqualTo(1);
        await Assert.That(await verifyDb.RolePermissions.CountAsync(cancellationToken)).IsEqualTo(1);
        await Assert.That(File.Exists(fixture.TokenPath)).IsFalse();
        await Assert.That(File.Exists(Path.Combine(fixture.DataPath, FurionIdentityBootstrapper.BootstrapLockFileName))).IsTrue().Because("the setup lock file stays on disk after the lock is released.");
    }

    /// <summary>
    /// 验证初始化成功写入一条成功审计且日志不泄露令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_Succeeded_RecordsSucceededAuditWithoutLoggingToken(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        var audit = new InMemoryAuthAuditStore();
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Loopback;
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var logger = new RecordingLogger();
        string token;
        int userId;
        await using (var db = fixture.CreateContext(clock))
        {
            var service = fixture.CreateService(db, clock, audit, accessor, logger);
            _ = await service.GetStatusAsync(cancellationToken);
            token = fixture.ReadTokenFile().Token;
            var result = await service.InitializeAsync(token, AdminUsername, string.Empty, ValidPassword, cancellationToken);
            userId = result.UserId;
        }

        var entries = await audit.GetRecentAsync(50, cancellationToken);
        var succeeded = entries.Where(static entry => entry.Outcome == FurionAuthAuditOutcome.Succeeded).ToArray();
        await Assert.That(succeeded).Count().IsEqualTo(1).Because("a successful interactive setup must write exactly one success audit entry.");
        await Assert.That(succeeded[0].Username).IsEqualTo(AdminUsername);
        await Assert.That(succeeded[0].UserId).IsEqualTo(userId);
        await Assert.That(succeeded[0].ProviderId).IsEqualTo(FurionIdentityProviders.Local);
        await Assert.That(succeeded[0].ClientAddress).IsEqualTo(IPAddress.Loopback.ToString());
        await Assert.That(succeeded[0].TimestampUtc).IsEqualTo(s_start);
        await Assert.That(logger.Entries.Any(entry => entry.Message.Contains(token, StringComparison.Ordinal))).IsFalse().Because("the setup token must never be written to the log.");
    }

    /// <summary>
    /// 执行一次初始化并记录结果
    /// </summary>
    /// <param name="service">初始化服务</param>
    /// <param name="token">初始化令牌</param>
    /// <param name="username">管理员用户名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>初始化尝试结果</returns>
    private static async Task<SetupAttempt> AttemptInitializeAsync(FurionIdentitySetupService service, string token, string username, CancellationToken cancellationToken)
    {
        try
        {
            var result = await service.InitializeAsync(token, username, string.Empty, ValidPassword, cancellationToken);
            return new SetupAttempt(true, result.UserId, null);
        }
        catch (FurionIdentityException exception)
        {
            return new SetupAttempt(false, 0, exception.Code);
        }
    }

    /// <summary>
    /// 用原生组件组装用户管理器
    /// </summary>
    /// <param name="db">身份域数据库上下文</param>
    /// <returns>用户管理器</returns>
    private static UserManager<FurionIdentityUser> CreateUserManager(FurionIdentityDbContext db)
        => new(
            new FurionIdentityUserStore(db),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<FurionIdentityUser>(),
            [new UserValidator<FurionIdentityUser>(new IdentityErrorDescriber())],
            [new PasswordValidator<FurionIdentityUser>(new IdentityErrorDescriber()), new FurionIdentityPasswordHardLimitValidator()],
            new FurionIdentityLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<FurionIdentityUser>>.Instance);

    /// <summary>
    /// 断言令牌文件已按敏感文件收紧访问
    /// </summary>
    /// <param name="path">令牌文件路径</param>
    [SupportedOSPlatform("windows")]
    private static async Task AssertWindowsTokenFileDaclAsync(string path)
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

        await Assert.That(security.AreAccessRulesProtected).IsTrue().Because("inherited access rules must be removed from the setup token file.");
        await Assert.That(rules).IsNotEmpty();
        await Assert.That(rules.All(static rule => rule.AccessControlType == AccessControlType.Allow)).IsTrue();
        var identities = rules.Select(static rule => (SecurityIdentifier)rule.IdentityReference).ToArray();
        await Assert.That(identities).Contains(currentUser!);
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        await Assert.That(identities.Where(identity => !permitted.Contains(identity)).ToArray()).IsEmpty();
    }

    /// <summary>
    /// 断言令牌文件存在且只允许属主访问
    /// </summary>
    /// <param name="path">令牌文件路径</param>
    private static async Task AssertTokenFileIsRestrictedAsync(string path)
    {
        await Assert.That(File.Exists(path)).IsTrue();
        if (OperatingSystem.IsWindows())
        {
            await AssertWindowsTokenFileDaclAsync(path);
            return;
        }

        await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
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
    /// 一次性初始化的尝试结果
    /// </summary>
    /// <param name="Succeeded">是否成功</param>
    /// <param name="UserId">成功时的管理员标识</param>
    /// <param name="ErrorCode">失败时的业务短码</param>
    private sealed record SetupAttempt(bool Succeeded, int UserId, string? ErrorCode);

    /// <summary>
    /// 令牌文件结构
    /// </summary>
    /// <param name="Token">初始化令牌</param>
    /// <param name="CreatedAtUtc">创建时刻</param>
    private sealed record TokenFile(string Token, DateTimeOffset CreatedAtUtc);

    /// <summary>
    /// 日志条目
    /// </summary>
    /// <param name="Level">日志级别</param>
    /// <param name="Message">日志文本</param>
    private sealed record LogEntry(LogLevel Level, string Message);

    /// <summary>
    /// 记录全部日志的日志器
    /// </summary>
    private sealed class RecordingLogger : ILogger<FurionIdentitySetupService>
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
    }

    /// <summary>
    /// 不执行吊销的令牌吊销器
    /// </summary>
    private sealed class NoopTokenRevoker : IFurionTokenRevoker
    {
        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>
    /// 验证并发读取状态只落一枚令牌，且令牌生成等待初始化锁
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStatusAsync_ConcurrentCalls_PersistSingleToken(CancellationToken cancellationToken)
    {
        using var fixture = new SetupFixture();
        var clock = new FakeTimeProvider(s_start);
        var available = new bool[8];
        await Task.WhenAll(Enumerable.Range(0, available.Length).Select(index => Task.Run(async () =>
        {
            await using var db = fixture.CreateContext(clock);
            var service = fixture.CreateService(db, clock);
            var status = await service.GetStatusAsync(cancellationToken);
            available[index] = status.SetupAvailable;
        }, cancellationToken)));

        await Assert.That(available).All(static value => value);
        await Assert.That(File.Exists(fixture.TokenPath)).IsTrue();
        await Assert.That(File.Exists(fixture.TokenPath + ".tmp")).IsFalse();
        var first = fixture.ReadTokenFile();

        _ = Directory.CreateDirectory(fixture.DataPath);
        var lockPath = Path.Combine(fixture.DataPath, FurionIdentityBootstrapper.BootstrapLockFileName);
        using var exclusive = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var canceled = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        await using var lockedDb = fixture.CreateContext(clock);
        var lockedService = fixture.CreateService(lockedDb, clock);
        _ = (await Assert.That(() => lockedService.GetStatusAsync(canceled.Token)).Throws<OperationCanceledException>())!;

        var after = fixture.ReadTokenFile();
        await Assert.That(after.Token).IsEqualTo(first.Token)
            .Because("a status read must not regenerate the token while the setup lock is held.");
    }

    /// <summary>
    /// 验证初始化状态与初始化端点纳入 IP 限流
    /// </summary>
    [Test]
    public async Task SetupEndpoints_UseIpRateLimitPolicy()
    {
        foreach (var methodName in new[] { "Status", "Initialize" })
        {
            var method = typeof(SetupController).GetMethod(methodName)!;
            var attribute = method.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true).SingleOrDefault();
            var rateLimiting = (await Assert.That(attribute).IsTypeOf<EnableRateLimitingAttribute>())!;
            await Assert.That(rateLimiting.PolicyName).IsEqualTo("furion-ip-fixed");
        }
    }

    /// <summary>
    /// 首次管理员初始化的最小测试夹具
    /// </summary>
    /// <remarks>
    /// 每个夹具使用独立临时目录里的 SQLite 库文件与插件数据目录，释放时整体删除。
    /// 数据库连接关闭连接池。
    /// </remarks>
    private sealed class SetupFixture : IDisposable
    {
        /// <summary>
        /// 临时根目录
        /// </summary>
        private readonly string _rootDirectory;

        /// <summary>
        /// 数据库上下文选项
        /// </summary>
        private readonly DbContextOptions<FurionIdentityDbContext> _options;

        /// <summary>
        /// 创建夹具并迁移数据库
        /// </summary>
        /// <param name="dataDirectoryName">数据目录名，默认 data</param>
        public SetupFixture(string? dataDirectoryName = null)
        {
            _rootDirectory = Path.Combine(Path.GetTempPath(), "furion-identity-setup-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(_rootDirectory);
            DataPath = Path.Combine(_rootDirectory, dataDirectoryName ?? "data");
            var databasePath = Path.Combine(_rootDirectory, "identity.db");
            _options = new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite($"Data Source={databasePath};Pooling=False")
                .Options;
            using var db = new FurionIdentityDbContext(_options);
            db.Database.Migrate();
        }

        /// <summary>
        /// 插件数据目录
        /// </summary>
        public string DataPath { get; }

        /// <summary>
        /// 初始化令牌文件路径
        /// </summary>
        public string TokenPath => Path.Combine(DataPath, FurionIdentitySetupService.SetupTokenFileName);

        /// <summary>
        /// 创建指向测试库的上下文
        /// </summary>
        /// <param name="clock">时钟，默认空表示用系统时钟</param>
        /// <returns>数据库上下文</returns>
        public FurionIdentityDbContext CreateContext(TimeProvider? clock = null) => new(_options, clock);

        /// <summary>
        /// 组装初始化服务
        /// </summary>
        /// <param name="db">数据库上下文</param>
        /// <param name="clock">时钟，默认空表示用系统时钟</param>
        /// <param name="audit">登录审计存储，默认空表示不写审计</param>
        /// <param name="httpContextAccessor">HTTP 上下文访问器，默认空表示取不到客户端地址</param>
        /// <param name="logger">日志记录器，默认空表示不记录</param>
        /// <returns>初始化服务</returns>
        public FurionIdentitySetupService CreateService(
            FurionIdentityDbContext db,
            TimeProvider? clock = null,
            IFurionAuthAuditStore? audit = null,
            IHttpContextAccessor? httpContextAccessor = null,
            ILogger<FurionIdentitySetupService>? logger = null)
        {
            var accounts = new FurionIdentityAccountService(CreateUserManager(db), db, new NoopTokenRevoker());
            var roles = new EntityFrameworkRoleStore(db, clock, audit);
            return new FurionIdentitySetupService(db, accounts, roles, DataPath, logger ?? NullLogger<FurionIdentitySetupService>.Instance, clock, audit, httpContextAccessor);
        }

        /// <summary>
        /// 直接写入一枚有效令牌文件
        /// </summary>
        /// <param name="token">令牌</param>
        /// <param name="createdAtUtc">创建时刻</param>
        public void WriteTokenFile(string token, DateTimeOffset createdAtUtc)
        {
            _ = Directory.CreateDirectory(DataPath);
            File.WriteAllText(TokenPath, JsonSerializer.Serialize(new TokenFile(token, createdAtUtc), s_tokenJsonOptions));
        }

        /// <summary>
        /// 读取令牌文件
        /// </summary>
        /// <returns>令牌文档</returns>
        public TokenFile ReadTokenFile()
            => JsonSerializer.Deserialize<TokenFile>(File.ReadAllText(TokenPath), s_tokenJsonOptions)!;

        /// <summary>
        /// 直接写入一个用户，等价于身份库已经有用户
        /// </summary>
        /// <param name="username">用户名</param>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task SeedUserAsync(string username, CancellationToken cancellationToken)
        {
            await using var db = CreateContext();
            db.Users.Add(new FurionIdentityUser
            {
                Username = username,
                DisplayName = username,
                PasswordHash = "not-a-real-password-hash",
                IsEnabled = true
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        /// <inheritdoc />
        public void Dispose() => DeleteDirectory(_rootDirectory);
    }
}
