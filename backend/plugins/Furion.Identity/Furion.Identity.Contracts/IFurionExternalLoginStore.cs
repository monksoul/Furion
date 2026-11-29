// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 外部身份绑定存储契约
/// </summary>
/// <remarks>
/// 一个用户可以绑定多个外部身份。
/// 同一租户里，提供者与唯一键相同的绑定只能有一条。
/// </remarks>
public interface IFurionExternalLoginStore
{
    /// <summary>
    /// 按外部身份查找已绑定用户
    /// </summary>
    /// <param name="providerId">外部提供者标识</param>
    /// <param name="externalKey">外部唯一键</param>
    /// <param name="tenantId">租户标识，没有时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已绑定时返回用户标识，未绑定时为空</returns>
    Task<int?> FindUserAsync(string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 绑定外部身份
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="providerId">外部提供者标识</param>
    /// <param name="externalKey">外部唯一键</param>
    /// <param name="tenantId">租户标识，没有时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task LinkAsync(int userId, string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 解除外部身份绑定
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="providerId">外部提供者标识</param>
    /// <param name="tenantId">租户标识，没有时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task UnlinkAsync(int userId, string providerId, string? tenantId, CancellationToken cancellationToken = default);
}
