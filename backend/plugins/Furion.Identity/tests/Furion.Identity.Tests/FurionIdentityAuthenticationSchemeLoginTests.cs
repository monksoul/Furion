// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Identity.Tests.Support;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Tests;

/// <summary>
/// 登录认证方式的逐分支测试
/// </summary>
/// <remarks>
/// 登录是整条认证链路的入口，每个拒绝分支都必须有独立断言。
/// 分支覆盖输入非法、限流锁定、内置默认口令、未知用户、停用用户、租户不符、口令错误、跨租户非成员、签发失败。
/// 成功分支同时钉住"清零失败计数"与"落成功审计"两件事。
/// </remarks>
public sealed class FurionIdentityAuthenticationSchemeLoginTests
{
    /// <summary>
    /// 输入非法时直接拒绝，不触发限流、查询与审计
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
    /// 匿名者反复错误登录时锁定时长按预算放大且有上限
    /// </summary>
    /// <remarks>
    /// 同一账号在退避窗口内前 3 次按原生时长锁定，之后每次翻倍，最长 24 小时。
    /// 锁定期间的尝试不刷新 LockoutEnd。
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
    /// 限流锁定时拒绝并落锁定审计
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
    /// 未知用户拒绝并记失败，响应耗时走等价口令校验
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
    /// 停用用户拒绝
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
    /// 用户所属租户与请求租户不一致时拒绝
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
    /// 口令错误时拒绝并记失败，不清零失败计数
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
    /// 宿主域用户不是请求租户的成员时拒绝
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
    /// 凭据正确时签发令牌、清零失败计数并落成功审计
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
    /// 签发失败时拒绝并落失败审计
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
}
