// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;

namespace Furion.Web.Authentication;

/// <summary>
/// 认证方式上下文
/// </summary>
/// <remarks>
/// 由大脑在请求入口创建，携带原始请求与归属信息。
/// 凭据形状由实现决定，契约不限制凭据模型。
/// </remarks>
public sealed class FurionAuthenticationContext
{
    /// <summary>
    /// 初始化认证方式上下文
    /// </summary>
    /// <param name="httpContext">当前请求的 HTTP 上下文</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="tenantId">当前租户标识，默认空表示没有租户</param>
    /// <param name="redirectUri">回调地址，默认空表示不是跳转流程</param>
    /// <param name="codeChallenge">PKCE 代码挑战，发起跳转时使用，默认空</param>
    /// <param name="codeVerifier">PKCE 代码校验串，回调换取令牌时使用，默认空</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionAuthenticationContext(HttpContext httpContext, string pluginId, string? tenantId = null, string? redirectUri = null, string? codeChallenge = null, string? codeVerifier = null)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        HttpContext = httpContext;
        PluginId = pluginId;
        TenantId = tenantId;
        RedirectUri = redirectUri;
        CodeChallenge = codeChallenge;
        CodeVerifier = codeVerifier;
    }

    /// <summary>
    /// 当前请求的 HTTP 上下文
    /// </summary>
    /// <remarks>
    /// 生命周期与当前请求一致。
    /// </remarks>
    public HttpContext HttpContext { get; }

    /// <summary>
    /// 归属插件标识
    /// </summary>
    /// <remarks>
    /// 由大脑在请求入口写入，插件不能修改。
    /// </remarks>
    public string PluginId { get; }

    /// <summary>
    /// 当前租户标识
    /// </summary>
    /// <remarks>
    /// 没有租户时为空。
    /// </remarks>
    public string? TenantId { get; }

    /// <summary>
    /// 回调地址
    /// </summary>
    /// <remarks>
    /// 只有跳转流程才有值。
    /// </remarks>
    public string? RedirectUri { get; }

    /// <summary>
    /// PKCE 代码挑战
    /// </summary>
    /// <remarks>
    /// 发起跳转时由大脑生成，认证方式原样放进授权地址。
    /// </remarks>
    public string? CodeChallenge { get; }

    /// <summary>
    /// PKCE 代码校验串
    /// </summary>
    /// <remarks>
    /// 回调时由状态串取回，认证方式用它换取令牌。
    /// </remarks>
    public string? CodeVerifier { get; }
}
