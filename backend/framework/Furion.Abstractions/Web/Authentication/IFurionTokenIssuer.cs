// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 令牌签发契约
/// </summary>
/// <remarks>
/// 由身份域权威插件实现，只为本域用户签发令牌。
/// 签发只允许在认证方式调用链内，普通插件直接调用时返回空。
/// 续期不受签发授权限制，令牌声明由实现构造。
/// </remarks>
public interface IFurionTokenIssuer
{
    /// <summary>
    /// 为用户签发令牌
    /// </summary>
    /// <remarks>
    /// 不在认证方式调用链内时返回空。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">当前租户标识，默认空表示没有租户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>令牌对，用户不存在或不可登录时为空</returns>
    /// <exception cref="ArgumentException">用户标识为空或只含空白时抛出</exception>
    Task<FurionTokenPair?> IssueAsync(string userId, string? tenantId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 用刷新令牌续期
    /// </summary>
    /// <remarks>
    /// 刷新令牌无效或已吊销时返回空。
    /// </remarks>
    /// <param name="refreshToken">刷新令牌</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>令牌对，刷新令牌无效或已吊销时为空</returns>
    /// <exception cref="ArgumentException">刷新令牌为空或只含空白时抛出</exception>
    Task<FurionTokenPair?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
}
