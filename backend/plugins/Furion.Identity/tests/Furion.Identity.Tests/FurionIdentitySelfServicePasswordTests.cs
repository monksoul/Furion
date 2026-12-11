// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Furion.Web.Authentication;
using Furion.Web.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 自助改密测试
/// </summary>
/// <remarks>
/// 只改令牌对应的本人账号，未认证或用户不存在返回 401。
/// 当前口令错误与新口令不合策略都拒绝，成功后吊销旧令牌。
/// </remarks>
public sealed class FurionIdentitySelfServicePasswordTests
{
    /// <summary>
    /// 验证一次成功的改密只校验一次当前口令
    /// </summary>
    /// <remarks>
    /// 当前口令只校验一次，重复校验会让 PBKDF2 开销翻倍。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_ValidRequest_VerifiesCurrentPasswordOnce(CancellationToken cancellationToken)
    {
        var countingHasher = new CountingPasswordHasher();
        using var fixture = await Fixture.CreateAsync("Valid1!Password", hasher: countingHasher);

        var result = await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "Another1!Password"), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(countingHasher.VerifyCalls).IsEqualTo(1)
            .Because("the current password must be verified once per change; a pre-check doubles the PBKDF2 cost.");
    }

    /// <summary>
    /// 验证当前口令不正确时按冻结码拒绝且不改口令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_WrongCurrent_ThrowsFrozenCode(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password");

        var exception = (await Assert.That(async () => await fixture.Controller.ChangePassword(new ChangePasswordRequest("wrong-password", "Another1!Password"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.current_password_incorrect");
        await Assert.That((await Assert.That(exception.Details).IsTypeOf<FurionResourceDenial>())!.StatusCode).IsEqualTo(403);
        await Assert.That(await fixture.UserManager.CheckPasswordAsync(fixture.User, "Valid1!Password")).IsTrue();
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证新口令不满足策略时按口令策略码拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_WeakNewPassword_ThrowsPasswordPolicy(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password");

        var exception = (await Assert.That(async () => await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "weak"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.password_policy");
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证口令正确且新口令合规时改密并吊销令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_ValidRequest_UpdatesPasswordAndRevokesTokens(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password");

        var result = await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "Another1!Password"), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(1);
        await Assert.That(await fixture.UserManager.CheckPasswordAsync(fixture.User, "Another1!Password")).IsTrue();
        await Assert.That(await fixture.UserManager.CheckPasswordAsync(fixture.User, "Valid1!Password")).IsFalse();
    }

    /// <summary>
    /// 验证必须先修改口令的账号改密后清除标记并吊销令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_MustChangePasswordUser_ClearsFlagAndRevokesTokens(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password");
        fixture.User.MustChangePassword = true;
        _ = await fixture.UserManager.UpdateAsync(fixture.User);

        var result = await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "Another1!Password"), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(fixture.User.MustChangePassword).IsFalse()
            .Because("a successful self-service password change must clear the forced-change flag.");
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证连续错误当前口令被限流并落失败审计
    /// </summary>
    /// <remarks>
    /// 自助改密与登录共用失败限流与审计，第 6 次尝试按同一冻结码拒绝。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_RepeatedWrongCurrentPassword_IsThrottledAndAudited(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password", withSecurityTrail: true);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var failure = (await Assert.That(async () => await fixture.Controller.ChangePassword(new ChangePasswordRequest("Wrong1!Password", "Another1!Password"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
            await Assert.That(failure.Code).IsEqualTo("user.current_password_incorrect");
        }

        var throttled = (await Assert.That(async () => await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "Another1!Password"), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;
        await Assert.That(throttled.Code).IsEqualTo("user.current_password_incorrect");

        var outcomes = (await fixture.Audit!.GetRecentAsync(50, cancellationToken)).Select(static entry => entry.Outcome).ToArray();
        await Assert.That(outcomes.Count(outcome => outcome == FurionAuthAuditOutcome.Failed)).IsGreaterThanOrEqualTo(5);
        await Assert.That(outcomes).Contains(FurionAuthAuditOutcome.LockedOut);

        await Assert.That(await fixture.UserManager.CheckPasswordAsync(fixture.User, "Valid1!Password")).IsTrue();
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证新口令超过登录上限时改密被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_NewPasswordLongerThanLoginLimit_IsRejected(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password");
        var tooLong = "Aa1!" + new string(Enumerable.Range(0, 125).Select(static index => (char)('a' + index % 26)).ToArray());

        var exception = (await Assert.That(async () => await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", tooLong), cancellationToken)).ThrowsExactly<FurionIdentityException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.password_policy");
        await Assert.That(await fixture.UserManager.CheckPasswordAsync(fixture.User, "Valid1!Password")).IsTrue();
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证恰好等于登录上限的新口令改密后可登录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_AcceptedPassword_CanLogIn(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password");
        var newPassword = "Aa1!" + new string(Enumerable.Range(0, 124).Select(static index => (char)('a' + index % 26)).ToArray());

        var result = await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", newPassword), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(await fixture.UserManager.CheckPasswordAsync(fixture.User, newPassword)).IsTrue();
        await Assert.That(fixture.Revoker.Calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证令牌缺少用户标识时返回 401
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_NoIdentifier_ReturnsUnauthorized(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password", identifier: null);

        var result = await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "Another1!Password"), cancellationToken);

        await Assert.That(result).IsTypeOf<UnauthorizedResult>();
    }

    /// <summary>
    /// 验证令牌指向的用户不存在时返回 401
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ChangePassword_UnknownUser_ReturnsUnauthorized(CancellationToken cancellationToken)
    {
        using var fixture = await Fixture.CreateAsync("Valid1!Password", identifier: "999");

        var result = await fixture.Controller.ChangePassword(new ChangePasswordRequest("Valid1!Password", "Another1!Password"), cancellationToken);

        await Assert.That(result).IsTypeOf<UnauthorizedResult>();
    }

    /// <summary>
    /// 测试夹具
    /// </summary>
    private sealed class Fixture : IDisposable
    {
        /// <summary>
        /// 服务容器
        /// </summary>
        private readonly ServiceProvider _provider;

        /// <summary>
        /// 初始化夹具
        /// </summary>
        /// <param name="provider">服务容器</param>
        /// <param name="controller">被测控制器</param>
        /// <param name="userManager">用户管理器</param>
        /// <param name="user">当前用户</param>
        /// <param name="revoker">令牌吊销记录</param>
        /// <param name="throttle">登录失败限流，未启用时为空</param>
        /// <param name="audit">登录审计存储，未启用时为空</param>
        /// <param name="db">事务用身份域数据库上下文</param>
        private Fixture(ServiceProvider provider, ProfileController controller, UserManager<FurionIdentityUser> userManager, FurionIdentityUser user, CountingRevoker revoker, FurionIdentityLoginThrottle? throttle, InMemoryAuthAuditStore? audit, FurionIdentityDbContext db)
        {
            _provider = provider;
            Controller = controller;
            UserManager = userManager;
            User = user;
            Revoker = revoker;
            Throttle = throttle;
            Audit = audit;
            Db = db;
        }

        /// <summary>
        /// 被测控制器
        /// </summary>
        public ProfileController Controller { get; }

        /// <summary>
        /// 用户管理器
        /// </summary>
        public UserManager<FurionIdentityUser> UserManager { get; }

        /// <summary>
        /// 当前用户
        /// </summary>
        public FurionIdentityUser User { get; }

        /// <summary>
        /// 令牌吊销记录
        /// </summary>
        public CountingRevoker Revoker { get; }

        /// <summary>
        /// 登录失败限流，未启用时为空
        /// </summary>
        public FurionIdentityLoginThrottle? Throttle { get; }

        /// <summary>
        /// 登录审计存储，未启用时为空
        /// </summary>
        public InMemoryAuthAuditStore? Audit { get; }

        /// <summary>
        /// 组装夹具
        /// </summary>
        /// <param name="password">初始口令</param>
        /// <param name="identifier">令牌里的用户标识，空表示未认证，默认 7</param>
        /// <param name="withSecurityTrail">是否装配登录限流与审计，默认假</param>
        /// <param name="hasher">口令哈希器，默认空表示用原生实现</param>
        /// <returns>夹具</returns>
        public static Task<Fixture> CreateAsync(string password, string? identifier = "7", bool withSecurityTrail = false, IPasswordHasher<FurionIdentityUser>? hasher = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            if (hasher is not null)
            {
                services.AddSingleton(hasher);
            }

            services.AddIdentityCore<FurionIdentityUser>();
            services.AddScoped<IPasswordValidator<FurionIdentityUser>, FurionIdentityPasswordHardLimitValidator>();
            var store = new InMemoryUserStore();
            services.AddSingleton<IUserStore<FurionIdentityUser>>(store);
            services.AddSingleton<IUserPasswordStore<FurionIdentityUser>>(store);
            var provider = services.BuildServiceProvider();
            var userManager = provider.GetRequiredService<UserManager<FurionIdentityUser>>();
            var passwordHasher = provider.GetRequiredService<IPasswordHasher<FurionIdentityUser>>();

            var user = new FurionIdentityUser { Id = 7, Username = "furion" };
            user.PasswordHash = passwordHasher.HashPassword(user, password);
            store.User = user;

            var principal = new ClaimsPrincipal(new ClaimsIdentity(
                identifier is null ? [] : [new Claim(ClaimTypes.NameIdentifier, identifier)],
                identifier is null ? null : "test"));
            var accessor = new FixedHttpContextAccessor(new DefaultHttpContext { User = principal });
            var revoker = new CountingRevoker();
            var throttle = withSecurityTrail ? new FurionIdentityLoginThrottle() : null;
            var audit = withSecurityTrail ? new InMemoryAuthAuditStore() : null;
            var db = new FurionIdentityDbContext(new DbContextOptionsBuilder<FurionIdentityDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options);

            var controller = new ProfileController(
                userManager,
                revoker,
                accessor,
                db,
                throttle,
                audit);

            return Task.FromResult(new Fixture(provider, controller, userManager, user, revoker, throttle, audit, db));
        }

        /// <summary>
        /// 事务用身份域数据库上下文
        /// </summary>
        public FurionIdentityDbContext Db { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            _provider.Dispose();
            Db.Dispose();
        }
    }

    /// <summary>
    /// 固定返回同一上下文的访问器
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private sealed class FixedHttpContextAccessor(HttpContext context) : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext
        {
            get => context;
            set => throw new NotSupportedException();
        }
    }

    /// <summary>
    /// 记录校验次数的口令哈希器
    /// </summary>
    private sealed class CountingPasswordHasher : IPasswordHasher<FurionIdentityUser>
    {
        /// <summary>
        /// 原生哈希实现
        /// </summary>
        private readonly PasswordHasher<FurionIdentityUser> _inner = new();

        /// <summary>
        /// 校验调用次数
        /// </summary>
        public int VerifyCalls { get; private set; }

        /// <inheritdoc />
        public string HashPassword(FurionIdentityUser user, string password) => _inner.HashPassword(user, password);

        /// <inheritdoc />
        public PasswordVerificationResult VerifyHashedPassword(FurionIdentityUser user, string hashedPassword, string providedPassword)
        {
            VerifyCalls++;
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    /// <summary>
    /// 记录调用次数的令牌吊销器
    /// </summary>
    private sealed class CountingRevoker : IFurionTokenRevoker
    {
        /// <summary>
        /// 调用次数
        /// </summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>
    /// 单用户内存存储
    /// </summary>
    private sealed class InMemoryUserStore : IUserStore<FurionIdentityUser>, IUserPasswordStore<FurionIdentityUser>
    {
        /// <summary>
        /// 存储里的唯一用户
        /// </summary>
        public FurionIdentityUser? User { get; set; }

        /// <inheritdoc />
        public Task<IdentityResult> CreateAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
            => Task.FromResult(User is not null && string.Equals(userId, User.Id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) ? User : null);

        /// <inheritdoc />
        public Task<FurionIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => Task.FromResult(User);

        /// <inheritdoc />
        public Task<string?> GetNormalizedUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Username.ToUpperInvariant());

        /// <inheritdoc />
        public Task<string> GetUserIdAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id.ToString(CultureInfo.InvariantCulture));

        /// <inheritdoc />
        public Task<string?> GetUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.Username);

        /// <inheritdoc />
        public Task SetNormalizedUserNameAsync(FurionIdentityUser user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task SetUserNameAsync(FurionIdentityUser user, string? userName, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
        {
            User = user;
            return Task.FromResult(IdentityResult.Success);
        }

        /// <inheritdoc />
        public Task<string?> GetPasswordHashAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult<string?>(user.PasswordHash);

        /// <inheritdoc />
        public Task SetPasswordHashAsync(FurionIdentityUser user, string? passwordHash, CancellationToken cancellationToken)
        {
            user.PasswordHash = passwordHash ?? string.Empty;
            User = user;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<bool> HasPasswordAsync(FurionIdentityUser user, CancellationToken cancellationToken) => Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));
    }
}
