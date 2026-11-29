// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.SignalR;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// SignalR 租户校验测试
/// </summary>
/// <remarks>
/// 已认证主体的令牌租户必须与请求租户一致。
/// 匿名调用与不在租户作用域的调用不做比对。
/// </remarks>
public sealed class FurionSignalRTenantTests
{
    /// <summary>
    /// 验证跨租户令牌被拒绝
    /// </summary>
    [Test]
    public async Task VerifyTenant_MismatchedTenant_Throws()
        => await Assert.That(() => FurionHubInvocationAuthorizationFilter.VerifyTenant(Principal("acme"), "globex")).ThrowsExactly<HubException>();

    /// <summary>
    /// 验证同租户令牌通过
    /// </summary>
    [Test]
    public async Task VerifyTenant_SameTenant_Passes()
        => await Assert.That(() => FurionHubInvocationAuthorizationFilter.VerifyTenant(Principal("acme"), "acme")).ThrowsNothing();

    /// <summary>
    /// 验证匿名调用不比对租户
    /// </summary>
    [Test]
    public async Task VerifyTenant_Anonymous_Passes()
        => await Assert.That(() => FurionHubInvocationAuthorizationFilter.VerifyTenant(new ClaimsPrincipal(new ClaimsIdentity()), "acme")).ThrowsNothing();

    /// <summary>
    /// 验证请求不在租户作用域时不比对
    /// </summary>
    [Test]
    public async Task VerifyTenant_NoRequestTenant_Passes()
        => await Assert.That(() => FurionHubInvocationAuthorizationFilter.VerifyTenant(Principal("acme"), null)).ThrowsNothing();

    /// <summary>
    /// 构造带租户声明的已认证主体
    /// </summary>
    /// <param name="tenantId">租户标识</param>
    /// <returns>已认证主体</returns>
    private static ClaimsPrincipal Principal(string tenantId) => new(
        new ClaimsIdentity(
            [new Claim(FurionDefaults.TenantClaimType, tenantId)],
            "furion"));
}
