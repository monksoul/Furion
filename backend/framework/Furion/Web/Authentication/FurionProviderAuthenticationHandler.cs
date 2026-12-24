// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Furion.Web.Authentication;

/// <summary>
/// 插件认证方式的原生认证处理器
/// </summary>
/// <remarks>
/// 全部插件认证方式共用一个原生认证方案。
/// 处理器按请求项描述解析目标插件，经插件边界调用目标插件的认证方式。
/// </remarks>
/// <param name="options">方案选项</param>
/// <param name="loggerFactory">日志工厂</param>
/// <param name="encoder">Url 编码器</param>
internal sealed class FurionProviderAuthenticationHandler(
    IOptionsMonitor<FurionProviderAuthenticationOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder) : AuthenticationHandler<FurionProviderAuthenticationOptions>(options, loggerFactory, encoder)
{
    /// <summary>
    /// 认证请求描述在请求项里的键名
    /// </summary>
    internal const string AuthenticationRequestItemKey = "Furion.ProviderAuthentication.Request";

    /// <summary>
    /// 令牌对在认证票据属性里的键名
    /// </summary>
    internal const string AuthenticationTokensItemKey = "Furion.ProviderAuthentication.Tokens";

    /// <inheritdoc />
    /// <remarks>
    /// 只处理登录与回调，请求项缺失或其余动作按不处理返回。
    /// 本方案只由大脑认证入口显式调用。
    /// 认证方式返回空按凭据无效失败，插件超时或故障按带回的状态码与错误码失败。
    /// </remarks>
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!TryGetRequest(out var request)
            || request.Operation is not (FurionProviderAuthenticationOperation.Login or FurionProviderAuthenticationOperation.Callback))
        {
            return AuthenticateResult.NoResult();
        }

        var scheme = FurionAuthenticationEntry.ResolveScheme(Context, request.Provider);
        if (scheme is null)
        {
            return Fail(StatusCodes.Status404NotFound, FurionAuthenticationErrorCodes.ProviderNotFound);
        }

        var call = FurionPluginBoundaryCall.Create(
            Context.RequestServices,
            Context,
            request.Provider,
            FurionAuthenticationEntry.BoundaryLogger(Context),
            FurionDefaults.WatchdogInvocationPhase);
        var grantAccessor = FurionAuthenticationEntry.ResolveGrantAccessor(Context);
        var (outcome, login) = await FurionPluginWatchdog.GuardResultAsync(
            async cancellationToken =>
            {
                using var grant = grantAccessor?.Begin();
                var authenticationContext = BuildAuthenticationContext(request);
                return request.Operation == FurionProviderAuthenticationOperation.Callback
                    ? await scheme.HandleCallbackAsync(authenticationContext, request.State ?? string.Empty, cancellationToken).ConfigureAwait(false)
                    : await scheme.AuthenticateAsync(authenticationContext, request.Credentials, cancellationToken).ConfigureAwait(false);
            },
            call).ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            var (statusCode, code) = FurionAuthenticationEntry.ResolveGuardFailure(outcome, StatusCodes.Status401Unauthorized, FurionAuthenticationErrorCodes.InvalidCredentials, request.Provider);
            return Fail(statusCode, code, outcome.Exception);
        }

        if (login is null)
        {
            return Fail(StatusCodes.Status401Unauthorized, FurionAuthenticationErrorCodes.InvalidCredentials);
        }

        var ticket = new AuthenticationTicket(login.Principal, Scheme.Name);
        ticket.Properties.Items[AuthenticationTokensItemKey] = JsonSerializer.Serialize(login.Tokens, FurionJsonSerializer.PlatformOptions);
        return AuthenticateResult.Success(ticket);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 跳转地址由插件的认证方式构造。
    /// 请求描述缺失、跳转不可用、插件故障或地址非法时按稳定错误码失败。
    /// </remarks>
    /// <exception cref="ArgumentNullException">认证属性为空时抛出</exception>
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        if (!TryGetRequest(out var request) || request.Operation != FurionProviderAuthenticationOperation.Challenge)
        {
            await WriteErrorAsync(StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.ChallengeUnavailable).ConfigureAwait(false);
            return;
        }

        var scheme = FurionAuthenticationEntry.ResolveScheme(Context, request.Provider);
        if (scheme is null || !scheme.SupportsChallenge)
        {
            await WriteErrorAsync(StatusCodes.Status404NotFound, FurionAuthenticationErrorCodes.ProviderNotFound).ConfigureAwait(false);
            return;
        }

        var call = FurionPluginBoundaryCall.Create(
            Context.RequestServices,
            Context,
            request.Provider,
            FurionAuthenticationEntry.BoundaryLogger(Context),
            FurionDefaults.WatchdogInvocationPhase);
        var (outcome, url) = await FurionPluginWatchdog.GuardResultAsync(
            cancellationToken => scheme.BuildChallengeUrlAsync(
                BuildAuthenticationContext(request),
                request.State ?? string.Empty,
                cancellationToken),
            call).ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            if (outcome.Status == FurionPluginGuardStatus.Canceled && Context.RequestAborted.IsCancellationRequested)
            {
                return;
            }

            var (statusCode, code) = FurionAuthenticationEntry.ResolveGuardFailure(outcome, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.ChallengeUnavailable, request.Provider);
            await WriteErrorAsync(statusCode, code).ConfigureAwait(false);
            return;
        }

        if (url is null || !url.IsAbsoluteUri || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            await WriteErrorAsync(StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.ChallengeUnavailable).ConfigureAwait(false);
            return;
        }

        Response.StatusCode = StatusCodes.Status302Found;
        Response.Headers.Location = url.ToString();
    }

    /// <summary>
    /// 从认证票据属性取回令牌对
    /// </summary>
    /// <param name="properties">认证票据属性</param>
    /// <returns>令牌对，缺失或非法时为空</returns>
    internal static FurionTokenPair? ResolveTokens(AuthenticationProperties? properties)
    {
        if (properties is null
            || !properties.Items.TryGetValue(AuthenticationTokensItemKey, out var json)
            || string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<FurionTokenPair>(json, FurionJsonSerializer.PlatformOptions);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// 取认证失败对应的状态码与错误码
    /// </summary>
    /// <remarks>
    /// 插件调用失败携带状态码与错误码，其余失败按凭据无效回 401。
    /// </remarks>
    /// <param name="result">认证结果</param>
    /// <param name="statusCode">状态码</param>
    /// <param name="code">错误码</param>
    /// <returns>认证失败由插件调用带回时为真</returns>
    internal static bool TryResolveFailure(AuthenticateResult result, out int statusCode, out string code)
    {
        if (result.Failure is FurionProviderAuthenticationFailure failure)
        {
            statusCode = failure.StatusCode;
            code = failure.Code;
            return true;
        }

        statusCode = StatusCodes.Status401Unauthorized;
        code = FurionAuthenticationErrorCodes.InvalidCredentials;
        return false;
    }

    /// <summary>
    /// 从请求项取回本次调用描述
    /// </summary>
    /// <param name="request">调用描述，缺失时为空</param>
    /// <returns>请求项存在且类型匹配时为真</returns>
    private bool TryGetRequest([NotNullWhen(true)] out FurionProviderAuthenticationRequest? request)
    {
        if (Context.Items.TryGetValue(AuthenticationRequestItemKey, out var value) && value is FurionProviderAuthenticationRequest typed)
        {
            request = typed;
            return true;
        }

        request = null;
        return false;
    }

    /// <summary>
    /// 组装认证方式上下文
    /// </summary>
    /// <param name="request">调用描述</param>
    /// <returns>认证方式上下文</returns>
    private FurionAuthenticationContext BuildAuthenticationContext(FurionProviderAuthenticationRequest request)
        => FurionAuthenticationEntry.BuildContext(Context, request.Provider, request.RedirectUri, request.CodeChallenge, request.CodeVerifier);

    /// <summary>
    /// 构造携带状态码与错误码的认证失败
    /// </summary>
    /// <param name="statusCode">状态码</param>
    /// <param name="code">错误码</param>
    /// <param name="innerException">插件调用失败原因，默认空表示凭据无效</param>
    /// <returns>认证失败结果</returns>
    private static AuthenticateResult Fail(int statusCode, string code, Exception? innerException = null)
        => AuthenticateResult.Fail(new FurionProviderAuthenticationFailure(statusCode, code, innerException));

    /// <summary>
    /// 写出统一错误信封
    /// </summary>
    /// <param name="statusCode">状态码</param>
    /// <param name="code">错误码</param>
    private Task WriteErrorAsync(int statusCode, string code)
        => FurionProblemResponse.WriteAsync(Context, statusCode, code, cancellationToken: Context.RequestAborted);

    /// <summary>
    /// 携带状态码与错误码的认证失败
    /// </summary>
    /// <param name="statusCode">状态码</param>
    /// <param name="code">错误码</param>
    /// <param name="innerException">插件调用失败原因，默认空表示凭据无效</param>
    private sealed class FurionProviderAuthenticationFailure(int statusCode, string code, Exception? innerException = null)
        : Exception("The provider authentication call failed with code " + code + ".", innerException)
    {
        /// <summary>
        /// HTTP 状态码
        /// </summary>
        public int StatusCode { get; } = statusCode;

        /// <summary>
        /// 稳定错误码
        /// </summary>
        public string Code { get; } = code;
    }
}
