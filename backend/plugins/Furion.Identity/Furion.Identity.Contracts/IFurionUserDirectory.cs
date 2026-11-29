// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 用户与角色目录，供其他插件查询
/// </summary>
/// <remarks>
/// 结果只读，不包含明文口令与口令散列。
/// 角色分配写面在 <see cref="IFurionUserDirectoryAdministration"/>。
/// 租户标识为空表示全局分配，对全部租户生效。
/// </remarks>
public interface IFurionUserDirectory
{
    /// <summary>
    /// 列出全部用户
    /// </summary>
    /// <remarks>
    /// 当前租户存在时只返回本租户用户。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部用户</returns>
    Task<IReadOnlyList<FurionUserDirectoryRow>> GetUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 列出全部角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部角色</returns>
    Task<IReadOnlyList<FurionRoleDirectoryRow>> GetRolesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 按标识查询用户
    /// </summary>
    /// <remarks>
    /// 当前租户存在时，不属于本租户的用户按查不到处理。
    /// </remarks>
    /// <param name="id">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>查到时返回用户，查不到时为空</returns>
    Task<FurionUserDirectoryRow?> FindUserAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// 查询用户在指定租户下的有效角色
    /// </summary>
    /// <remarks>
    /// 有效角色包含全局分配与指定租户分配。
    /// 当前租户存在时只允许查询本租户用户或全局用户。
    /// 跨租户查询抛业务码 <c>tenant.forbidden</c>。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示只看全局分配</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色关联记录，用户不存在时为空清单</returns>
    /// <exception cref="FurionException">跨租户访问时抛出</exception>
    Task<IReadOnlyList<FurionUserRoleRow>> GetUserRolesAsync(int userId, string? tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 查询用户在各租户段下的角色
    /// </summary>
    /// <remarks>
    /// 当前租户存在时只允许查询本租户用户或全局用户。
    /// 跨租户查询抛业务码 <c>tenant.forbidden</c>。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色关联记录，用户不存在时为空清单</returns>
    /// <exception cref="FurionException">跨租户访问时抛出</exception>
    Task<IReadOnlyList<FurionUserRoleRow>> GetAllUserRolesAsync(int userId, CancellationToken cancellationToken = default);
}
