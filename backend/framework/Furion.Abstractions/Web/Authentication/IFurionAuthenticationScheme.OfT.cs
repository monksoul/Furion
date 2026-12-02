// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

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
