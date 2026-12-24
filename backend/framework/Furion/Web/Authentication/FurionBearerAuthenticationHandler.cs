// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Furion.Web.Authentication;

/// <summary>
/// Furion 令牌认证处理器
/// </summary>
/// <remarks>
/// 请求头带 Bearer 令牌时按签发方找到对应身份域的认证守门校验。
/// 没有签发方时按宿主域处理，校验失败时返回认证失败。
/// 请求头没有 Bearer 令牌时不作处理，本方案不替换宿主默认认证方案。
/// </remarks>
/// <param name="options">方案选项</param>
/// <param name="loggerFactory">日志工厂</param>
/// <param name="encoder">Url 编码器</param>
internal sealed class FurionBearerAuthenticationHandler(
    IOptionsMonitor<FurionBearerOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder) : AuthenticationHandler<FurionBearerOptions>(options, loggerFactory, encoder)
{
    /// <summary>
    /// 本次请求的认证结果缓存
    /// </summary>
    private Task<AuthenticateResult>? _result;

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => _result ??= AuthenticateCoreAsync();

    /// <summary>
    /// 执行一次令牌校验
    /// </summary>
    /// <returns>认证结果</returns>
    private async Task<AuthenticateResult> AuthenticateCoreAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith(FurionDefaults.BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = header[FurionDefaults.BearerPrefix.Length..].Trim();
        var httpContext = Request.HttpContext;
        var hostRealm = FurionAuthenticationRealms.ResolveHostRealm(httpContext.RequestServices);
        var issuer = FurionAuthenticationRealms.ReadIssuer(token);
        var realm = issuer ?? hostRealm;
        FurionAuthenticationGateBinding? binding;
        try
        {
            binding = FurionAuthenticationRealms.ResolveGate(httpContext, realm, hostRealm);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogError(exception, "Resolving the authentication gate failed; the request is rejected with {ErrorCode}.", FurionAuthenticationErrorCodes.GateFaulted);
            return AuthenticateResult.Fail(FurionAuthenticationErrorCodes.GateFaulted);
        }

        if (binding is null)
        {
            return AuthenticateResult.Fail(issuer is null ? FurionAuthenticationErrorCodes.GateMissing : FurionAuthenticationErrorCodes.InvalidToken);
        }

        var services = httpContext.RequestServices;
        var call = FurionPluginBoundaryCall.Create(services, httpContext, binding.PluginId, Logger, FurionDefaults.WatchdogInvocationPhase);
        var (outcome, principal) = await FurionPluginWatchdog.GuardResultAsync(
            cancellationToken => binding.Gate.ValidateTokenAsync(token, cancellationToken),
            call).ConfigureAwait(false);

        if (outcome.Succeeded)
        {
            return principal is not null
                ? AuthenticateResult.Success(new AuthenticationTicket(FurionAuthenticationRealms.BindRealm(principal, realm), Scheme.Name))
                : AuthenticateResult.Fail(FurionAuthenticationErrorCodes.InvalidToken);
        }

        return outcome.Status switch
        {
            FurionPluginGuardStatus.TimedOut => AuthenticateResult.Fail(FurionAuthenticationErrorCodes.GateTimeout),
            FurionPluginGuardStatus.Faulted => AuthenticateResult.Fail(FurionAuthenticationErrorCodes.GateFaulted),
            _ => AuthenticateResult.Fail(FurionAuthenticationErrorCodes.InvalidToken)
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// 未认证时回 401，带 WWW-Authenticate 与稳定错误码。
    /// 错误码取认证失败的真实原因。
    /// </remarks>
    /// <exception cref="ArgumentNullException">认证属性为空时抛出</exception>
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var result = await Context.AuthenticateAsync(Scheme.Name).ConfigureAwait(false);
        var reason = result.Failure?.Message;
        var code = string.IsNullOrEmpty(reason) ? FurionAuthenticationErrorCodes.NotAuthenticated : reason;
        Response.Headers.WWWAuthenticate = FurionDefaults.BearerPrefix.Trim();
        await FurionProblemResponse.WriteAsync(
            Context,
            StatusCodes.Status401Unauthorized,
            code,
            title: "Unauthorized",
            cancellationToken: Context.RequestAborted).ConfigureAwait(false);
    }
}
