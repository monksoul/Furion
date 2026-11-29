// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 认证方式契约
/// </summary>
/// <remarks>
/// 由身份类插件实现，一个插件一份。
/// </remarks>
public interface IFurionAuthenticationScheme
{
    /// <summary>
    /// 是否支持跳转式认证
    /// </summary>
    /// <remarks>
    /// 为假时大脑只提供登录端点，不提供跳转与回调端点。
    /// </remarks>
    bool SupportsChallenge { get; }

    /// <summary>
    /// 令牌签发插件标识
    /// </summary>
    /// <remarks>
    /// 为空表示本插件签发和撤销自己的令牌。
    /// 第三方登录把令牌委托给身份插件时，填身份插件的标识。
    /// </remarks>
    string? TokenAuthorityPluginId => null;

    /// <summary>
    /// 登录请求体类型
    /// </summary>
    /// <remarks>
    /// 声明后大脑按这个类型反序列化请求体，格式非法即 400。
    /// 为空表示实现自行解析请求。
    /// </remarks>
    Type? LoginRequestType => null;

    /// <summary>
    /// 处理直接登录
    /// </summary>
    /// <remarks>
    /// 凭据无效时返回空，登录端点返回 401。
    /// </remarks>
    /// <param name="context">认证方式上下文</param>
    /// <param name="credentials">按登录请求体类型反序列化的凭据，未声明类型时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>登录结果，凭据无效时为空</returns>
    Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, object? credentials, CancellationToken cancellationToken = default);

    /// <summary>
    /// 构造跳转地址
    /// </summary>
    /// <remarks>
    /// 支持 PKCE 的实现必须把 <see cref="FurionAuthenticationContext.CodeChallenge" /> 作为 <c>code_challenge</c> 放进授权地址。
    /// 授权地址的 <c>code_challenge_method</c> 必须为 S256。
    /// </remarks>
    /// <param name="context">认证方式上下文</param>
    /// <param name="state">防伪状态值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>跳转地址，不支持跳转时为空</returns>
    Task<Uri?> BuildChallengeUrlAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
        => Task.FromResult<Uri?>(null);

    /// <summary>
    /// 处理跳转回调
    /// </summary>
    /// <remarks>
    /// 支持 PKCE 的实现必须把 <see cref="FurionAuthenticationContext.CodeVerifier"/> 放进换取令牌的请求。
    /// </remarks>
    /// <param name="context">认证方式上下文</param>
    /// <param name="state">防伪状态值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>登录结果，回调非法或未绑定用户时为空</returns>
    Task<FurionLoginResult?> HandleCallbackAsync(FurionAuthenticationContext context, string state, CancellationToken cancellationToken = default)
        => Task.FromResult<FurionLoginResult?>(null);
}

/// <summary>
/// 带登录请求体类型的认证方式契约
/// </summary>
/// <remarks>
/// 声明登录请求体类型，大脑按该类型反序列化后交给实现。
/// 未声明类型的实现继续使用非泛型版本，自行解析请求体。
/// </remarks>
/// <typeparam name="TLoginRequest">登录请求体类型</typeparam>
public interface IFurionAuthenticationScheme<TLoginRequest> : IFurionAuthenticationScheme
    where TLoginRequest : class
{
    /// <summary>
    /// 处理直接登录
    /// </summary>
    /// <param name="context">认证方式上下文</param>
    /// <param name="credentials">已反序列化的登录请求体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>登录结果，凭据无效时为空</returns>
    Task<FurionLoginResult?> AuthenticateAsync(FurionAuthenticationContext context, TLoginRequest credentials, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    Type? IFurionAuthenticationScheme.LoginRequestType => typeof(TLoginRequest);

    /// <inheritdoc />
    Task<FurionLoginResult?> IFurionAuthenticationScheme.AuthenticateAsync(FurionAuthenticationContext context, object? credentials, CancellationToken cancellationToken) =>
        credentials is TLoginRequest typed
            ? AuthenticateAsync(context, typed, cancellationToken)
            : Task.FromResult<FurionLoginResult?>(null);
}
