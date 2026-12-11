// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Claims;

namespace Furion.Identity.Security;

/// <summary>
/// 角色与权限分配的提权守卫
/// </summary>
/// <remarks>
/// 写入前核对调用者是否持有待授予的全部权限。
/// </remarks>
internal static class FurionIdentityEscalationGuard
{
    /// <summary>
    /// 校验调用者持有全部待授予权限
    /// </summary>
    /// <param name="principal">调用者身份</param>
    /// <param name="grantedPermissions">待授予的权限码</param>
    /// <exception cref="ArgumentNullException">调用者身份或待授予权限为空时抛出</exception>
    /// <exception cref="FurionIdentityException">调用者缺少任一权限时抛出</exception>
    public static void EnsurePermissionsGrantable(ClaimsPrincipal principal, IEnumerable<string> grantedPermissions)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(grantedPermissions);

        if (grantedPermissions.Any(permission => !FurionPermissionMatcher.Grants(principal, permission, FurionIdentityAuthenticationGate.PermissionClaimType)))
        {
            throw FurionIdentityException.RoleAssignmentEscalation();
        }
    }
}
