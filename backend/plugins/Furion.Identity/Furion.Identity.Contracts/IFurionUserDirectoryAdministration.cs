// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 用户角色分配写面
/// </summary>
/// <remarks>
/// 仅管理面可解析，非管理面插件解析为空。
/// 全量替换只影响指定租户段，全局分配与其他租户分配不变。
/// 租户段不许分配内置管理员，分配成功后用户全部令牌立即失效。
/// </remarks>
public interface IFurionUserDirectoryAdministration
{
    /// <summary>
    /// 全量替换用户在指定租户下的角色分配
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示全局分配</param>
    /// <param name="roleIds">角色标识清单，超过 64 项拒绝</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>替换成功返回真，用户不存在返回假</returns>
    /// <exception cref="ArgumentNullException">角色标识清单为空时抛出</exception>
    /// <exception cref="FurionException">角色标识非法、超量或越权分配时抛出</exception>
    Task<bool> AssignUserRolesAsync(int userId, string? tenantId, IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default);
}
