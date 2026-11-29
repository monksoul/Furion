// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Claims;

namespace Furion.Web.Authentication;

/// <summary>
/// 登录成功结果
/// </summary>
/// <remarks>
/// 认证方式把已认证的原生主体与令牌对交给大脑，HTTP 响应体由大脑另行映射。
/// </remarks>
public sealed record FurionLoginResult
{
    /// <summary>
    /// 初始化登录成功结果
    /// </summary>
    /// <param name="principal">已认证的原生主体</param>
    /// <param name="tokens">访问令牌与刷新令牌</param>
    /// <exception cref="ArgumentNullException">主体或令牌对为空时抛出</exception>
    /// <exception cref="ArgumentException">主体未携带已认证身份时抛出</exception>
    public FurionLoginResult(ClaimsPrincipal principal, FurionTokenPair tokens)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(tokens);
        if (principal.Identity?.IsAuthenticated != true)
        {
            throw new ArgumentException("The login principal must carry an authenticated identity.", nameof(principal));
        }

        Principal = principal;
        Tokens = tokens;
    }

    /// <summary>
    /// 已认证的原生主体
    /// </summary>
    public ClaimsPrincipal Principal { get; }

    /// <summary>
    /// 访问令牌与刷新令牌
    /// </summary>
    public FurionTokenPair Tokens { get; }
}
