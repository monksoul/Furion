// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Web.Administration;

/// <summary>
/// 访问管理面契约
/// </summary>
/// <remarks>
/// 由认证插件实现，一个宿主只允许一个插件提供。
/// 提供方必须在清单 <c>administrationContracts</c> 里声明本契约，并按租户与调用者权限收口。
/// 实现抛出的业务异常必须带 <see cref="FurionException.SourcePluginId" />，空白标识必须抛 <see cref="ArgumentException" />。
/// </remarks>
public interface IFurionAccessAdministration
{
    /// <summary>
    /// 提供本契约的插件标识
    /// </summary>
    string ProviderPluginId { get; }

    /// <summary>
    /// 列出用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户清单</returns>
    Task<IReadOnlyList<FurionUserRow>> ListUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 查找单个用户
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户行，用户不存在时为空</returns>
    Task<FurionUserRow?> FindUserAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 创建用户
    /// </summary>
    /// <param name="request">创建请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新用户标识</returns>
    Task<string> CreateUserAsync(FurionUserCreateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新用户资料与启停状态
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="request">更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新成功返回真，用户不存在返回假</returns>
    Task<bool> UpdateUserAsync(string userId, FurionUserUpdateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除用户
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回真，用户不存在返回假</returns>
    Task<bool> DeleteUserAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 重置用户口令
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="newPassword">新明文口令</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>重置成功返回真，用户不存在返回假</returns>
    Task<bool> ResetUserPasswordAsync(string userId, string newPassword, CancellationToken cancellationToken = default);

    /// <summary>
    /// 列出角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色清单</returns>
    Task<IReadOnlyList<FurionRoleRow>> ListRolesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 创建角色
    /// </summary>
    /// <param name="request">创建请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新角色标识</returns>
    Task<string> CreateRoleAsync(FurionRoleCreateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新角色
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="request">更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新成功返回真，角色不存在返回假</returns>
    Task<bool> UpdateRoleAsync(string roleId, FurionRoleUpdateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除角色
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回真，角色不存在返回假</returns>
    Task<bool> DeleteRoleAsync(string roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取角色已授予的权限
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完整权限码清单，角色不存在时为空</returns>
    Task<IReadOnlyList<string>?> GetRolePermissionsAsync(string roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 全量替换角色权限
    /// </summary>
    /// <remarks>
    /// 权限码必须是 <see cref="IFurionPermissionCatalog" /> 里登记的完整码。
    /// </remarks>
    /// <param name="roleId">角色标识</param>
    /// <param name="permissions">完整权限码清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>替换成功返回真，角色不存在返回假</returns>
    Task<bool> SetRolePermissionsAsync(string roleId, IReadOnlyList<string> permissions, CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取用户已分配的角色
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色标识清单，用户不存在时为空</returns>
    Task<IReadOnlyList<string>?> GetUserRolesAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 全量替换用户角色分配
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="roleIds">角色标识清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>替换成功返回真，用户不存在返回假</returns>
    Task<bool> SetUserRolesAsync(string userId, IReadOnlyList<string> roleIds, CancellationToken cancellationToken = default);
}
