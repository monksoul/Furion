// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 角色与权限授予存储契约
/// </summary>
/// <remarks>
/// 按用户查询和写入都必须带上租户标识，空表示全局分配。
/// 读取角色与权限时包含全局分配与指定租户分配。
/// </remarks>
public interface IFurionRoleStore
{
    /// <summary>
    /// 读取用户角色
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户在指定租户下的角色名清单</returns>
    Task<IReadOnlyList<string>> GetRolesAsync(int userId, string tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取用户权限
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户在指定租户下的权限码清单</returns>
    Task<IReadOnlyList<string>> GetPermissionsAsync(int userId, string tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取指定角色的权限并集
    /// </summary>
    /// <param name="roleIds">角色标识清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这些角色授予的权限码并集</returns>
    /// <exception cref="NotSupportedException">存储实现不支持按角色标识查询权限时抛出</exception>
    Task<IReadOnlyList<string>> GetPermissionsForRoleIdsAsync(IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This role store does not support querying permissions by role identifiers.");

    /// <summary>
    /// 全量替换用户在指定租户下的角色
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识</param>
    /// <param name="roles">角色名清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task AssignRolesAsync(int userId, string tenantId, IReadOnlyList<string> roles, CancellationToken cancellationToken = default);
}
