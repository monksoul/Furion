// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 租户成员关系存储契约
/// </summary>
/// <remarks>
/// 一个用户可以是多个租户的成员。
/// 成员关系包含用户归属租户与角色授权租户。
/// </remarks>
public interface IFurionTenantMembershipStore
{
    /// <summary>
    /// 读取用户所属租户
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户所属的租户标识清单</returns>
    Task<IReadOnlyList<string>> GetTenantsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判断用户是否属于指定租户
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是成员返回真，不是成员返回假</returns>
    Task<bool> IsMemberAsync(int userId, string tenantId, CancellationToken cancellationToken = default);
}
