// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 外部身份绑定查询契约
/// </summary>
/// <remarks>
/// 供第三方登录插件在回调中查询已绑定用户。
/// 只能查询，不能绑定或解绑。写操作走管理面契约。
/// </remarks>
public interface IFurionExternalLoginLookup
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
}
