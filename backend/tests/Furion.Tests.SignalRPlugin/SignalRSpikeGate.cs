// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Claims;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 探针插件的认证与权限判定实现
/// </summary>
/// <remarks>
/// <c>granted</c> 令牌给类型权限，<c>invoke-granted</c> 令牌再加方法权限。
/// <c>limited</c> 令牌只认证不给权限，其余令牌判为非法。
/// <c>hang-granted</c> 令牌检查方法权限时一直挂起。
/// </remarks>
public sealed class SignalRSpikeGate : IFurionAuthenticationGate
{
    /// <summary>
    /// 权限声明类型
    /// </summary>
    public const string PermissionClaimType = "perm";

    /// <summary>
    /// 类型权限完整码
    /// </summary>
    public const string TypePermission = "signalr-plugin.signalr.spike";

    /// <summary>
    /// 方法权限完整码
    /// </summary>
    public const string MethodPermission = "signalr-plugin.signalr.invoke";

    /// <summary>
    /// 挂起模式声明类型
    /// </summary>
    public const string HangClaimType = "mode";

    /// <summary>
    /// 挂起模式声明值
    /// </summary>
    public const string HangClaimValue = "hang";

    /// <inheritdoc />
    public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        ClaimsPrincipal? principal = token switch
        {
            "granted" => Create(TypePermission),
            "invoke-granted" => Create(TypePermission, MethodPermission),
            "hang-granted" => CreateHanging(),
            "limited" => Create(),
            _ => null
        };
        return Task.FromResult(principal);
    }

    /// <inheritdoc />
    public async Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default)
    {
        if (principal.HasClaim(HangClaimType, HangClaimValue) && string.Equals(permission, MethodPermission, StringComparison.Ordinal))
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return principal.HasClaim(PermissionClaimType, permission);
    }

    /// <summary>
    /// 构造带权限声明的认证主体
    /// </summary>
    /// <param name="permissions">完整权限码</param>
    /// <returns>认证主体</returns>
    private static ClaimsPrincipal Create(params string[] permissions) =>
        new(new ClaimsIdentity(permissions.Select(static permission => new Claim(PermissionClaimType, permission)), "spike"));

    /// <summary>
    /// 构造带权限声明与挂起模式的认证主体
    /// </summary>
    /// <returns>认证主体</returns>
    private static ClaimsPrincipal CreateHanging() =>
        new(new ClaimsIdentity(new[]
        {
            new Claim(PermissionClaimType, TypePermission),
            new Claim(PermissionClaimType, MethodPermission),
            new Claim(HangClaimType, HangClaimValue)
        }, "spike"));
}
