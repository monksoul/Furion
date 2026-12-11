// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using Microsoft.AspNetCore.Identity;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 登录认证方式的逐分支测试
/// </summary>
/// <remarks>
/// 每个拒绝分支都有独立断言。
/// 成功分支同时覆盖失败计数清零与成功审计。
/// </remarks>
public sealed class FurionIdentityAuthenticationSchemeLoginTests
{
    /// <summary>
    /// 验证非法输入被拒且不计失败不写审计
    /// </summary>
    /// <param name="username">用户名</param>
    /// <param name="password">口令</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("", "Passw0rd!")]
    [Arguments("   ", "Passw0rd!")]
    [Arguments("username", "")]
    [Arguments("username", "   ")]
    [Arguments("0123456789012345678901234567890123", "Passw0rd!")]
    [Arguments("username", "0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901234567")]
    public async Task AuthenticateAsync_MalformedCredentials_ReturnsNull(string username, string password, CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        var context = host.CreateContext();

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials(username, password), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(0);
        await Assert.That(await host.RecentOutcomesAsync()).IsEmpty();
    }

    /// <summary>
    /// 验证反复失败时锁定翻倍有上限，清锁后可登录
    /// </summary>
    /// <remarks>
    /// 同一账号在退避窗口内前 3 次按原生时长锁定，之后每次翻倍，最长 24 小时。
    /// 管理员清锁后账号所有者可以立即登录。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_RepeatedAnonymousFailures_EscalateLockoutWithinCapAndOwnerCanRecover(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        var user = host.AddUser("target", "Passw0rd!");
        const int rounds = 4;

        for (var round = 1; round <= rounds; round++)
        {
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                var response = await host.Scheme.AuthenticateAsync(host.CreateContext(), new IdentityCredentials("target", "Wrong1!Password"), cancellationToken);
                await Assert.That(response).IsNull();
            }

            if (await host.Users.GetLockoutEndDateAsync(user) is not null && round < rounds)
            {
                await host.Users.SetLockoutEndDateAsync(user, null);
                await host.Users.ResetAccessFailedCountAsync(user);
            }
        }

        var lockoutEnd = await host.Users.GetLockoutEndDateAsync(user);
        await Assert.That(lockoutEnd).IsNotNull().Because("the escalated lockout must stay enforced after the budget is exhausted");
        var remaining = lockoutEnd!.Value - DateTimeOffset.UtcNow;
        await Assert.That(remaining).IsGreaterThan(TimeSpan.FromMinutes(9)).Because("the fourth lockout is doubled to twice the native five minutes");
        await Assert.That(remaining).IsLessThanOrEqualTo(TimeSpan.FromHours(FurionIdentityPersistentLockoutBackoff.MaxLockoutHours)).Because("the escalated lockout must stay within the cap");

        var outcomes = await host.RecentOutcomesAsync();
        await Assert.That(outcomes.Count(outcome => outcome == FurionAuthAuditOutcome.LockedOut)).IsEqualTo(rounds).Because("every lockout must be audited");

        await host.Users.SetLockoutEndDateAsync(user, null);
        await host.Users.ResetAccessFailedCountAsync(user);
        var success = await host.Scheme.AuthenticateAsync(host.CreateContext(), new IdentityCredentials("target", "Passw0rd!"), cancellationToken);
        await Assert.That(success).IsNotNull().Because("the account owner must be able to sign in after an administrator clears the lockout");
    }

    /// <summary>
    /// 验证锁定期到期后失败计数清零，单次失败不会立即再次锁定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_AfterLockoutExpires_SingleFailureDoesNotRelock(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        var user = host.AddUser("expired-lockout", "Passw0rd!");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            _ = await host.Users.AccessFailedAsync(user);
        }

        _ = await host.Users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(-1));

        var response = await host.Scheme.AuthenticateAsync(
            host.CreateContext(),
            new IdentityCredentials("expired-lockout", "Wrong1!Password"),
            cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(await host.Users.IsLockedOutAsync(user)).IsFalse().Because("an expired lockout must not relock after one failed password");
        await Assert.That(await host.Users.GetAccessFailedCountAsync(user)).IsEqualTo(1).Because("the failed count must restart after the lockout window");
        var outcomes = await host.RecentOutcomesAsync();
        await Assert.That(outcomes[0]).IsEqualTo(FurionAuthAuditOutcome.Failed);
    }

    /// <summary>
    /// 验证可替换的限流实现能决定锁定是否写审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_CustomThrottle_ControlsLockoutAudit(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("locked", "Passw0rd!");
        host.Throttle.Locked = true;
        host.Throttle.AuditLockouts = false;

        var response = await host.Scheme.AuthenticateAsync(host.CreateContext(), new IdentityCredentials("locked", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(await host.RecentOutcomesAsync()).IsEmpty()
            .Because("a replaceable throttle implementation must decide whether a lockout is audited");
    }

    /// <summary>
    /// 验证限流锁定时拒绝并写锁定审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_ThrottleLocked_ReturnsNullAndAuditsLockout(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("locked", "Passw0rd!");
        host.Throttle.Locked = true;
        var context = host.CreateContext();

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("locked", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(0);
        await Assert.That(await host.RecentOutcomesAsync()).IsEquivalentTo([FurionAuthAuditOutcome.LockedOut], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证锁定账号被拒时校验一次口令并写锁定审计
    /// </summary>
    /// <remarks>
    /// 锁定账号与未知账号必须消耗同样次数的口令校验，否则响应耗时会泄露账号状态。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_UserLockedOut_ConsumesVerificationTime(CancellationToken cancellationToken)
    {
        var hasher = new CountingPasswordHasher();
        using var host = LoginSchemeHost.Create(hasher);
        var user = host.AddUser("locked", "Passw0rd!");
        _ = await host.Users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(5));
        var context = host.CreateContext();
        var before = hasher.VerifyCalls;

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("locked", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(hasher.VerifyCalls - before).IsEqualTo(1)
            .Because("a locked account must consume the same verification time as an unknown account.");
        await Assert.That(await host.RecentOutcomesAsync(cancellationToken)).IsEquivalentTo([FurionAuthAuditOutcome.LockedOut], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证未知用户被拒并记失败与审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_UnknownUser_ReturnsNullAndRecordsFailure(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        var context = host.CreateContext();

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("nobody", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(1);
        await Assert.That(await host.RecentOutcomesAsync()).IsEquivalentTo([FurionAuthAuditOutcome.Failed], CollectionOrdering.Matching);
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证停用用户被拒并记失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_DisabledUser_ReturnsNullAndRecordsFailure(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("disabled", "Passw0rd!", enabled: false);
        var context = host.CreateContext();

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("disabled", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(1);
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证用户租户与请求租户不一致时被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_TenantMismatch_ReturnsNullAndRecordsFailure(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("tenant-user", "Passw0rd!", tenantId: "t1");
        var context = host.CreateContext(tenantId: "t2");

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("tenant-user", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(1);
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证口令错误被拒且不清零失败计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_WrongPassword_ReturnsNullAndRecordsFailure(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("known", "Passw0rd!");
        var context = host.CreateContext();

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("known", "WrongPass1!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(1);
        await Assert.That(host.Throttle.ResetCount).IsEqualTo(0);
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证宿主域用户不是请求租户成员时被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_CrossTenantMembershipMissing_ReturnsNullAndRecordsFailure(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("host-user", "Passw0rd!");
        var context = host.CreateContext(tenantId: "t9");

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("host-user", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(1);
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证凭据正确时签发令牌并清零计数、写成功审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_ValidCredentials_IssuesTokensResetsThrottleAndAuditsSuccess(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        var user = host.AddUser("member", "Passw0rd!");
        host.Membership.Add(user.Id, "t3");
        await host.Roles.AssignRolesAsync(user.Id, "t3", ["administrator"], cancellationToken);
        var context = host.CreateContext(tenantId: "t3");

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("member", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNotNull();
        await Assert.That(response!.Principal.FindFirstValue(ClaimTypes.Name)).IsEqualTo("member");
        await Assert.That(response.Principal.FindFirstValue(ClaimTypes.NameIdentifier)).IsEqualTo(user.Id.ToString(CultureInfo.InvariantCulture));
        await Assert.That(response.Principal.IsInRole("administrator")).IsTrue();
        await Assert.That(response.Tokens).IsSameReferenceAs(host.Issuer.Pair);
        await Assert.That(host.Issuer.LastTenantId).IsEqualTo("t3");
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(1);
        await Assert.That(host.Throttle.ResetCount).IsEqualTo(1);
        await Assert.That(host.Throttle.FailureCount).IsEqualTo(0);
        await Assert.That(await host.RecentOutcomesAsync()).IsEquivalentTo([FurionAuthAuditOutcome.Succeeded], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证签发失败时拒绝并写失败审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticateAsync_IssuerReturnsNull_ReturnsNullAndAuditsFailure(CancellationToken cancellationToken)
    {
        using var host = LoginSchemeHost.Create();
        host.AddUser("member", "Passw0rd!");
        host.Issuer.Pair = null;
        var context = host.CreateContext();

        var response = await host.Scheme.AuthenticateAsync(context, new IdentityCredentials("member", "Passw0rd!"), cancellationToken);

        await Assert.That(response).IsNull();
        await Assert.That(host.Issuer.IssueCount).IsEqualTo(1);
        await Assert.That(await host.RecentOutcomesAsync()).IsEquivalentTo([FurionAuthAuditOutcome.Failed], CollectionOrdering.Matching);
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
}
