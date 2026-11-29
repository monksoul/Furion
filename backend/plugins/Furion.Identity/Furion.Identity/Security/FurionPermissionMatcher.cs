// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Claims;

namespace Furion.Identity.Security;

/// <summary>
/// 权限标识匹配规则
/// </summary>
/// <remarks>
/// 精确匹配时放行，持有通配 <c>*</c> 时放行。
/// 持有目标权限任一层父级的 <c>manage</c> 时放行。
/// 都不满足时返回假。
/// </remarks>
internal static class FurionPermissionMatcher
{
    /// <summary>
    /// 通配权限标识
    /// </summary>
    private const string WildcardPermission = FurionDefaults.WildcardPermission;

    /// <summary>
    /// 判断一组已持有权限是否覆盖目标权限
    /// </summary>
    /// <param name="grantedPermissions">已持有的权限完整码</param>
    /// <param name="requiredPermission">目标权限完整码</param>
    /// <returns>覆盖时为真</returns>
    /// <exception cref="ArgumentNullException">已持有权限清单或目标权限为空时抛出</exception>
    public static bool Grants(IEnumerable<string> grantedPermissions, string requiredPermission)
    {
        ArgumentNullException.ThrowIfNull(grantedPermissions);
        ArgumentNullException.ThrowIfNull(requiredPermission);

        var granted = grantedPermissions as ICollection<string> ?? [.. grantedPermissions];
        if (granted.Count == 0)
        {
            return false;
        }

        if (granted.Contains(WildcardPermission) || granted.Contains(requiredPermission))
        {
            return true;
        }
        for (var index = requiredPermission.LastIndexOf('.'); index > 0; index = requiredPermission.LastIndexOf('.', index - 1))
        {
            if (granted.Contains(string.Concat(requiredPermission.AsSpan(0, index), ".manage")))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断主体是否覆盖目标权限
    /// </summary>
    /// <param name="principal">已认证主体</param>
    /// <param name="requiredPermission">目标权限完整码</param>
    /// <param name="permissionClaimType">权限声明类型</param>
    /// <returns>覆盖时为真</returns>
    /// <exception cref="ArgumentNullException">主体、目标权限或声明类型为空时抛出</exception>
    public static bool Grants(ClaimsPrincipal principal, string requiredPermission, string permissionClaimType)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(requiredPermission);
        ArgumentNullException.ThrowIfNull(permissionClaimType);

        return Grants(principal.FindAll(permissionClaimType).Select(static claim => claim.Value), requiredPermission);
    }
}
