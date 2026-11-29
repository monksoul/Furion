// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests.MinimalIdentityPlugin;

/// <summary>
/// 最简身份插件的认证守门
/// </summary>
/// <remarks>
/// 令牌校验转交插件内的自签令牌服务，权限检查只认是否已登录。
/// 不实现角色与权限模型，用来验证宿主只经认证接口消费插件。
/// </remarks>
/// <param name="tokens">插件内的自签令牌服务</param>
internal sealed class MinimalIdentityGate(MinimalIdentityTokenService tokens) : IFurionAuthenticationGate
{
    /// <inheritdoc />
    public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
        => Task.FromResult(tokens.Validate(token));

    /// <inheritdoc />
    public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default)
        => Task.FromResult(principal.Identity?.IsAuthenticated == true);
}
