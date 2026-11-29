// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 令牌吊销契约
/// </summary>
/// <remarks>
/// 由身份插件实现，全宿主唯一，两个成员都必须实现。
/// 登出与账号状态变化时调用，吊销按用户粒度生效。
/// 已签发的访问令牌立即失效。
/// </remarks>
public interface IFurionTokenRevoker
{
    /// <summary>
    /// 吊销指定用户的全部令牌
    /// </summary>
    /// <remarks>
    /// 用户标识无法解析或用户不存在时视为已完成。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 吊销多个用户的全部令牌
    /// </summary>
    /// <remarks>
    /// 角色权限或名称变更时调用。
    /// 实现必须一次整批吊销，不得逐个转调 <see cref="RevokeAllAsync"/>。
    /// </remarks>
    /// <param name="userIds">用户标识清单，空清单时立即返回</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">用户标识清单为空时抛出</exception>
    Task RevokeManyAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);
}
