// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 一次插件认证方式调用的请求描述
/// </summary>
internal sealed class FurionProviderAuthenticationRequest
{
    /// <summary>
    /// 初始化请求描述
    /// </summary>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="operation">调用动作</param>
    /// <param name="credentials">大脑反序列化所得的凭据，非登录动作为空</param>
    /// <param name="state">防伪状态串，非跳转流程为空</param>
    /// <param name="redirectUri">回调地址，非跳转流程为空</param>
    /// <param name="codeChallenge">PKCE 代码挑战，发起跳转时使用，默认空</param>
    /// <param name="codeVerifier">PKCE 代码校验串，回调换取令牌时使用，默认空</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    private FurionProviderAuthenticationRequest(
        string provider,
        FurionProviderAuthenticationOperation operation,
        object? credentials = null,
        string? state = null,
        string? redirectUri = null,
        string? codeChallenge = null,
        string? codeVerifier = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        Provider = provider;
        Operation = operation;
        Credentials = credentials;
        State = state;
        RedirectUri = redirectUri;
        CodeChallenge = codeChallenge;
        CodeVerifier = codeVerifier;
    }

    /// <summary>
    /// 认证方式插件标识
    /// </summary>
    internal string Provider { get; }

    /// <summary>
    /// 调用动作
    /// </summary>
    internal FurionProviderAuthenticationOperation Operation { get; }

    /// <summary>
    /// 大脑按登录请求体类型反序列化所得的凭据
    /// </summary>
    /// <remarks>
    /// 认证方式未声明登录请求体类型或不是登录动作时为空。
    /// </remarks>
    internal object? Credentials { get; }

    /// <summary>
    /// 防伪状态串
    /// </summary>
    /// <remarks>
    /// 只有跳转流程与回调才有值。
    /// </remarks>
    internal string? State { get; }

    /// <summary>
    /// 回调地址
    /// </summary>
    /// <remarks>
    /// 只有跳转流程与回调才有值。
    /// </remarks>
    internal string? RedirectUri { get; }

    /// <summary>
    /// PKCE 代码挑战
    /// </summary>
    /// <remarks>
    /// 只有跳转流程才有值，认证方式原样放进授权地址。
    /// </remarks>
    internal string? CodeChallenge { get; }

    /// <summary>
    /// PKCE 代码校验串
    /// </summary>
    /// <remarks>
    /// 只有回调才有值，认证方式换取令牌时使用。
    /// </remarks>
    internal string? CodeVerifier { get; }

    /// <summary>
    /// 构造直接登录的请求描述
    /// </summary>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="credentials">大脑按登录请求体类型反序列化所得的凭据</param>
    /// <returns>直接登录的请求描述</returns>
    internal static FurionProviderAuthenticationRequest Login(string provider, object? credentials)
        => new(provider, FurionProviderAuthenticationOperation.Login, credentials);

    /// <summary>
    /// 构造跳转回调的请求描述
    /// </summary>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="state">防伪状态串</param>
    /// <param name="redirectUri">回调地址</param>
    /// <param name="codeVerifier">PKCE 代码校验串，未使用时为空</param>
    /// <returns>跳转回调的请求描述</returns>
    internal static FurionProviderAuthenticationRequest Callback(string provider, string state, string? redirectUri, string? codeVerifier)
        => new(provider, FurionProviderAuthenticationOperation.Callback, state: state, redirectUri: redirectUri, codeVerifier: codeVerifier);

    /// <summary>
    /// 构造发起跳转的请求描述
    /// </summary>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="state">防伪状态串</param>
    /// <param name="redirectUri">回调地址</param>
    /// <param name="codeChallenge">PKCE 代码挑战</param>
    /// <returns>发起跳转的请求描述</returns>
    internal static FurionProviderAuthenticationRequest Challenge(string provider, string state, string redirectUri, string codeChallenge)
        => new(provider, FurionProviderAuthenticationOperation.Challenge, state: state, redirectUri: redirectUri, codeChallenge: codeChallenge);
}

/// <summary>
/// 插件认证方式的调用动作
/// </summary>
internal enum FurionProviderAuthenticationOperation
{
    /// <summary>
    /// 直接登录
    /// </summary>
    Login,

    /// <summary>
    /// 跳转回调
    /// </summary>
    Callback,

    /// <summary>
    /// 发起跳转
    /// </summary>
    Challenge
}
