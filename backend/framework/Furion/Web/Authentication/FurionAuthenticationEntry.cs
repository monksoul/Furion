// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;

namespace Furion.Web.Authentication;

/// <summary>
/// 大脑提供的统一认证端点
/// </summary>
/// <remarks>
/// 挂载统一认证入口的全部端点。
/// 路径固定，不依赖是否安装了身份插件。
/// 认证方式按插件归属解析，插件卸载后端点还在，但解析不到对应实现。
/// </remarks>
internal static class FurionAuthenticationEntry
{
    /// <summary>
    /// 内容类型
    /// </summary>
    private const string JsonContentType = "application/json";

    /// <summary>
    /// 登录与续期请求体字节上限
    /// </summary>
    /// <remarks>
    /// 超过上限的请求体直接拒绝。
    /// </remarks>
    private const long MaxCredentialBodyBytes = 64 * 1024;

    /// <summary>
    /// 挂载统一认证入口端点
    /// </summary>
    /// <param name="routes">端点路由构建器</param>
    /// <exception cref="ArgumentNullException">端点路由构建器为空时抛出</exception>
    internal static void Map(IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        string[] json = [JsonContentType];
        var options = routes.ServiceProvider.GetRequiredService<FurionOptions>();
        var routePrefix = options.RoutePrefix;
        var auth = routes.MapGroup(FurionDefaults.AuthenticationPath(routePrefix)).WithTags(FurionDefaults.AuthenticationRouteSegment);

        var login = auth.MapPost("/{provider}/login", (Func<HttpContext, string, Task>)LoginAsync)
            .WithMetadata(
                new EndpointDescriptionAttribute("Fallback login endpoint for a provider whose scheme cannot be resolved; every activated provider is documented with its own login path and login request type."),
                new AcceptsMetadata(json, typeof(JsonElement), false),
                new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(FurionLoginResponse), json))
            .AllowAnonymous();
        RequireRateLimit(login, options);

        auth.MapGet("/me", (Func<HttpContext, Task>)MeAsync)
            .WithMetadata(new FurionRealmAttribute(FurionRealmAttribute.Any))
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(FurionCurrentUserResponse), json))
            .RequireAuthorization(FurionDefaults.FurionPolicyName);

        auth.MapGet("/providers", (Func<HttpContext, Task>)ProvidersAsync)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(FurionAuthenticationProvider[]), json))
            .AllowAnonymous();

        var refresh = auth.MapPost("/{provider}/refresh", (Func<HttpContext, string, Task>)RefreshAsync)
            .WithMetadata(
                new AcceptsMetadata(json, typeof(RefreshTokenRequest), false),
                new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(FurionTokenPair), json))
            .AllowAnonymous();
        RequireRateLimit(refresh, FurionDefaults.RefreshRateLimitPolicy, options);

        auth.MapPost("/{provider}/logout", (Func<HttpContext, string, Task>)LogoutAsync)
            .WithMetadata(new FurionRealmAttribute(FurionRealmAttribute.Any))
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status204NoContent, typeof(void), []))
            .RequireAuthorization(FurionDefaults.FurionPolicyName);

        var challenge = auth.MapGet("/{provider}/challenge", (Func<HttpContext, string, string?, Task>)ChallengeAsync)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status302Found, typeof(void), []))
            .AllowAnonymous();
        RequireRateLimit(challenge, options);

        var callback = auth.MapGet("/{provider}/callback", (Func<HttpContext, string, string?, Task>)CallbackAsync)
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(FurionLoginResponse), json))
            .AllowAnonymous();
        RequireRateLimit(callback, options);

        var exchange = auth.MapPost("/{provider}/exchange", (Func<HttpContext, string, Task>)ExchangeAsync)
            .WithMetadata(
                new AcceptsMetadata(json, typeof(LoginExchangeRequest), false),
                new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(FurionLoginResponse), json))
            .AllowAnonymous();
        RequireRateLimit(exchange, options);
    }

    /// <summary>
    /// 仅在启用限流时挂限流策略
    /// </summary>
    /// <param name="builder">端点构建器</param>
    /// <param name="options">大脑配置</param>
    private static void RequireRateLimit(IEndpointConventionBuilder builder, FurionOptions options)
        => RequireRateLimit(builder, FurionDefaults.IpRateLimitPolicy, options);

    /// <summary>
    /// 仅在启用限流时挂指定限流策略
    /// </summary>
    /// <param name="builder">端点构建器</param>
    /// <param name="policy">限流策略名</param>
    /// <param name="options">大脑配置</param>
    private static void RequireRateLimit(IEndpointConventionBuilder builder, string policy, FurionOptions options)
    {
        if (options.RequestSecurity.IpRateLimitEnabled)
        {
            builder.RequireRateLimiting(policy);
        }
    }

    /// <summary>
    /// 读取插件注册的认证方式
    /// </summary>
    /// <remarks>
    /// 插件未注册认证方式时返回假。
    /// 解析抛异常时返回假并带出异常。
    /// </remarks>
    /// <param name="services">插件服务提供器</param>
    /// <param name="scheme">认证方式，未注册或不可解析时为空</param>
    /// <param name="failure">解析失败时的异常，未注册时为空</param>
    /// <returns>是否拿到认证方式</returns>
    /// <exception cref="ArgumentNullException">插件服务提供器为空时抛出</exception>
    private static bool TryResolveScheme(IServiceProvider services, out IFurionAuthenticationScheme? scheme, out Exception? failure)
    {
        ArgumentNullException.ThrowIfNull(services);

        try
        {
            scheme = services.GetService(typeof(IFurionAuthenticationScheme)) as IFurionAuthenticationScheme;
            failure = null;
            return scheme is not null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            scheme = null;
            failure = ex;
            return false;
        }
    }

    /// <summary>
    /// 登记插件认证方式
    /// </summary>
    /// <remarks>
    /// 插件未注册认证方式时不做任何登记。
    /// 认证方式不可解析时记警告，不进入认证方式清单。
    /// </remarks>
    /// <param name="registry">认证方式登记表</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="displayName">认证方式显示名</param>
    /// <param name="pluginServices">插件根服务提供器</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">认证方式登记表或日志记录器为空时抛出</exception>
    internal static void RegisterProviderLogin(FurionProviderLoginRegistry registry, string pluginId, string displayName, IServiceProvider pluginServices, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);

        using var scope = pluginServices.GetService<IServiceScopeFactory>()?.CreateScope();
        var services = scope?.ServiceProvider ?? pluginServices;
        if (!TryResolveScheme(services, out var scheme, out var failure))
        {
            if (failure is not null)
            {
                logger.LogWarning(failure, "Authentication scheme of plugin {PluginId} cannot be resolved; its login request body is described as arbitrary JSON.", pluginId);
            }

            return;
        }

        var resolved = scheme!;
        var tokenAuthority = string.IsNullOrWhiteSpace(resolved.TokenAuthorityPluginId) ? pluginId : resolved.TokenAuthorityPluginId;
        registry.Set(pluginId, displayName, resolved.SupportsChallenge, resolved.SupportsSetup, resolved.LoginRequestType, tokenAuthority);
    }

    /// <summary>
    /// 按认证方式登录
    /// </summary>
    /// <remarks>
    /// 认证方式声明登录请求体类型时按类型反序列化，未声明时把原始请求体交给认证方式。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="provider">认证方式插件标识</param>
    private static async Task LoginAsync(HttpContext context, string provider)
    {
        ApplyNoStore(context);
        var scheme = ResolveScheme(context, provider);
        if (scheme is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status404NotFound, FurionAuthenticationErrorCodes.ProviderNotFound).ConfigureAwait(false);
            return;
        }

        object? credentials = null;
        var body = await ReadBoundedBodyAsync(context.Request, context.RequestAborted).ConfigureAwait(false);
        if (body is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
            return;
        }

        if (scheme.LoginRequestType is { } loginRequestType)
        {
            try
            {
                credentials = JsonSerializer.Deserialize(body, loginRequestType, FurionJsonSerializer.PlatformOptions);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException)
            {
                await WriteErrorAsync(context, StatusCodes.Status400BadRequest, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
                return;
            }
        }
        else
        {
            context.Request.Body = new ReadOnlyMemoryStream(body);
            context.Request.ContentLength = body.Length;
        }

        var result = await AuthenticateProviderAsync(context, FurionProviderAuthenticationRequest.Login(provider, credentials)).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            await WriteAuthenticationFailureAsync(context, result).ConfigureAwait(false);
            return;
        }

        if (ResolveLoginBody(result) is not { } loginBody)
        {
            await WriteErrorAsync(context, StatusCodes.Status502BadGateway, FurionAuthenticationErrorCodes.ProviderFaulted).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        await context.Response.WriteAsJsonAsync(loginBody, FurionJsonSerializer.PlatformOptions, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取当前用户
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private static async Task MeAsync(HttpContext context)
    {
        ApplyNoStore(context);
        var principal = context.User;
        if (principal.Identity?.IsAuthenticated != true)
        {
            await WriteErrorAsync(context, StatusCodes.Status401Unauthorized, FurionAuthenticationErrorCodes.NotAuthenticated).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        await context.Response.WriteAsJsonAsync(new FurionCurrentUserResponse(
            principal.FindFirstValue(ClaimTypes.NameIdentifier),
            principal.FindFirstValue(ClaimTypes.Name),
            principal.GetDisplayName(),
            principal.FindFirstValue(ClaimTypes.Email),
            [.. principal.FindAll(ClaimTypes.Role).Select(static claim => claim.Value)])
        {
            MustChangePassword = principal.HasClaim(claim => claim.Type == FurionDefaults.MustChangePasswordClaimType)
        }, FurionJsonSerializer.PlatformOptions, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 列出宿主域的认证方式
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private static async Task ProvidersAsync(HttpContext context)
    {
        ApplyNoStore(context);
        var providers = new List<FurionAuthenticationProvider>();
        if (context.RequestServices.GetService<FurionProviderLoginRegistry>() is { } registry)
        {
            var hostRealm = FurionAuthenticationRealms.ResolveHostRealm(context.RequestServices);
            var gateOwners = FurionAuthenticationRealms.ResolveGateOwners(context.RequestServices);
            foreach (var entry in FurionAuthenticationRealms.FilterHostProviders(registry.Snapshot(), hostRealm, gateOwners))
            {
                providers.Add(new FurionAuthenticationProvider(entry.PluginId, entry.DisplayName, entry.SupportsChallenge, entry.SupportsSetup));
            }
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        await context.Response.WriteAsJsonAsync(providers.ToArray(), FurionJsonSerializer.PlatformOptions, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 解析令牌签发插件
    /// </summary>
    /// <param name="providerScope">认证方式插件作用域</param>
    /// <param name="provider">认证方式插件标识</param>
    /// <returns>签发与撤销令牌的插件标识</returns>
    private static string ResolveTokenAuthority(IServiceScope providerScope, string provider)
        => FurionTokenAuthority.Resolve(providerScope.ServiceProvider, provider);

    /// <summary>
    /// 按认证方式登出并吊销当前用户的全部令牌
    /// </summary>
    /// <remarks>
    /// 令牌所属域与令牌签发插件不一致时返回 403。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="provider">认证方式插件标识</param>
    private static async Task LogoutAsync(HttpContext context, string provider)
    {
        ApplyNoStore(context);
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var registry = context.RequestServices.GetService<FurionDynamicServiceRegistry>();
        if (registry is null || string.IsNullOrWhiteSpace(userId))
        {
            await WriteErrorAsync(context, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.RevokerMissing).ConfigureAwait(false);
            return;
        }

        using var providerScope = registry.CreatePluginScope(provider);
        var authority = ResolveTokenAuthority(providerScope, provider);
        var hostRealm = FurionAuthenticationRealms.ResolveHostRealm(context.RequestServices);
        if (!string.Equals(authority, FurionAuthenticationRealms.ResolveRealm(context.User, hostRealm), StringComparison.Ordinal))
        {
            await WriteErrorAsync(context, StatusCodes.Status403Forbidden, FurionAuthenticationErrorCodes.Forbidden).ConfigureAwait(false);
            return;
        }

        using var authorityScope = string.Equals(authority, provider, StringComparison.Ordinal)
            ? null
            : registry.CreatePluginScope(authority);
        var tokenServices = authorityScope?.ServiceProvider ?? providerScope.ServiceProvider;
        if (tokenServices.GetService<IFurionTokenRevoker>() is not { } revoker)
        {
            await WriteErrorAsync(context, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.RevokerMissing).ConfigureAwait(false);
            return;
        }

        var call = FurionPluginBoundaryCall.Create(context.RequestServices, context, authority, BoundaryLogger(context), FurionDefaults.WatchdogInvocationPhase);
        var (outcome, _) = await FurionPluginWatchdog.GuardResultAsync(
            async cancellationToken =>
            {
                await revoker.RevokeAllAsync(userId, cancellationToken).ConfigureAwait(false);
                return true;
            },
            call).ConfigureAwait(false);
        if (!outcome.Succeeded)
        {
            await WriteGuardFailureAsync(context, outcome, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.RevokerMissing, provider).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }

    /// <summary>
    /// 按认证方式用刷新令牌续期
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="provider">认证方式插件标识</param>
    private static async Task RefreshAsync(HttpContext context, string provider)
    {
        ApplyNoStore(context);
        var refreshBody = await ReadBoundedBodyAsync(context.Request, context.RequestAborted).ConfigureAwait(false);
        if (refreshBody is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
            return;
        }

        RefreshTokenRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<RefreshTokenRequest>(refreshBody, FurionJsonSerializer.PlatformOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException)
        {
            request = null;
        }

        if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
            return;
        }

        var registry = context.RequestServices.GetService<FurionDynamicServiceRegistry>();
        if (registry is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.IssuerMissing).ConfigureAwait(false);
            return;
        }

        using var providerScope = registry.CreatePluginScope(provider);
        var authority = ResolveTokenAuthority(providerScope, provider);
        using var authorityScope = string.Equals(authority, provider, StringComparison.Ordinal)
            ? null
            : registry.CreatePluginScope(authority);
        var tokenServices = authorityScope?.ServiceProvider ?? providerScope.ServiceProvider;
        if (tokenServices.GetService<IFurionTokenIssuer>() is not { } issuer)
        {
            await WriteErrorAsync(context, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.IssuerMissing).ConfigureAwait(false);
            return;
        }

        var call = FurionPluginBoundaryCall.Create(context.RequestServices, context, authority, BoundaryLogger(context), FurionDefaults.WatchdogInvocationPhase);
        var (outcome, pair) = await FurionPluginWatchdog.GuardResultAsync(
            cancellationToken => issuer.RefreshAsync(request.RefreshToken, cancellationToken),
            call).ConfigureAwait(false);
        if (!outcome.Succeeded)
        {
            await WriteGuardFailureAsync(context, outcome, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.IssuerMissing, provider).ConfigureAwait(false);
            return;
        }

        if (pair is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status401Unauthorized, FurionAuthenticationErrorCodes.InvalidToken).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        await context.Response.WriteAsJsonAsync(pair, FurionJsonSerializer.PlatformOptions, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 跳转到外部身份授权地址
    /// </summary>
    /// <remarks>
    /// 成功后回 302 跳转并下发防伪绑定 Cookie。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="returnTo">登录完成后跳转的站内路径，空表示返回登录响应</param>
    private static async Task ChallengeAsync(HttpContext context, string provider, string? returnTo)
    {
        ApplyNoStore(context);
        var scheme = ResolveScheme(context, provider);
        if (scheme is null || !scheme.SupportsChallenge)
        {
            await WriteErrorAsync(context, StatusCodes.Status404NotFound, FurionAuthenticationErrorCodes.ProviderNotFound).ConfigureAwait(false);
            return;
        }

        if (!TryNormalizeReturnTo(returnTo, out var normalizedReturnTo))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
            return;
        }

        var redirectUri = BuildCallbackUri(context, provider);
        if (redirectUri is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status501NotImplemented, FurionAuthenticationErrorCodes.ChallengeUnavailable).ConfigureAwait(false);
            return;
        }

        var binding = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var codeVerifier = CreateCodeVerifier();
        var codeChallenge = CreateCodeChallenge(codeVerifier);
        var state = context.RequestServices.GetRequiredService<FurionExternalLoginStateProtector>().Create(provider, redirectUri, binding, codeVerifier, normalizedReturnTo);
        var options = context.RequestServices.GetRequiredService<FurionOptions>();
        var routePrefix = options.RoutePrefix;
        var secureCookie = RequiresSecureCookie(context, options);
        context.Response.Cookies.Append(FurionDefaults.ExternalLoginBindingCookieName, binding, new CookieOptions
        {
            HttpOnly = true,
            Secure = secureCookie,
            SameSite = SameSiteMode.Lax,
            Path = BuildBindingCookiePath(context, routePrefix),
            MaxAge = TimeSpan.FromMinutes(10),
            IsEssential = true
        });
        context.Items[FurionProviderAuthenticationHandler.AuthenticationRequestItemKey] = FurionProviderAuthenticationRequest.Challenge(provider, state, redirectUri, codeChallenge);
        await context.ChallengeAsync(FurionDefaults.ProviderAuthenticationScheme).ConfigureAwait(false);
    }

    /// <summary>
    /// 处理外部身份回调
    /// </summary>
    /// <remarks>
    /// 状态串或绑定 Cookie 不合法时回 400。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="state">回跳状态串</param>
    private static async Task CallbackAsync(HttpContext context, string provider, string? state)
    {
        ApplyNoStore(context);
        var scheme = ResolveScheme(context, provider);
        if (scheme is null || !scheme.SupportsChallenge)
        {
            await WriteErrorAsync(context, StatusCodes.Status404NotFound, FurionAuthenticationErrorCodes.ProviderNotFound).ConfigureAwait(false);
            return;
        }
        var options = context.RequestServices.GetRequiredService<FurionOptions>();
        var routePrefix = options.RoutePrefix;
        var binding = context.Request.Cookies[FurionDefaults.ExternalLoginBindingCookieName];
        if (!context.RequestServices.GetRequiredService<FurionExternalLoginStateProtector>().TryConsume(state ?? string.Empty, provider, binding, out var redirectUri, out var codeVerifier, out var returnTo))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, FurionAuthenticationErrorCodes.StateInvalid).ConfigureAwait(false);
            return;
        }

        context.Response.Cookies.Delete(FurionDefaults.ExternalLoginBindingCookieName, new CookieOptions
        {
            Path = BuildBindingCookiePath(context, routePrefix),
            Secure = RequiresSecureCookie(context, options),
            SameSite = SameSiteMode.Lax
        });

        var callbackUri = redirectUri ?? BuildCallbackUri(context, provider);
        var result = await AuthenticateProviderAsync(
            context,
            FurionProviderAuthenticationRequest.Callback(provider, state ?? string.Empty, callbackUri, codeVerifier)).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            await WriteAuthenticationFailureAsync(context, result).ConfigureAwait(false);
            return;
        }

        if (ResolveLoginBody(result) is not { } loginBody)
        {
            await WriteErrorAsync(context, StatusCodes.Status502BadGateway, FurionAuthenticationErrorCodes.ProviderFaulted).ConfigureAwait(false);
            return;
        }

        if (!string.IsNullOrEmpty(returnTo))
        {
            var code = context.RequestServices.GetRequiredService<FurionExternalLoginExchangeStore>().Issue(provider, loginBody);
            context.Response.Headers.Location = AppendQuery(returnTo, provider, code);
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.StatusCode = StatusCodes.Status302Found;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        await context.Response.WriteAsJsonAsync(loginBody, FurionJsonSerializer.PlatformOptions, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 用一次性完成码兑换登录结果
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="provider">认证方式插件标识</param>
    private static async Task ExchangeAsync(HttpContext context, string provider)
    {
        ApplyNoStore(context);
        var scheme = ResolveScheme(context, provider);
        if (scheme is null || !scheme.SupportsChallenge)
        {
            await WriteErrorAsync(context, StatusCodes.Status404NotFound, FurionAuthenticationErrorCodes.ProviderNotFound).ConfigureAwait(false);
            return;
        }

        var body = await ReadBoundedBodyAsync(context.Request, context.RequestAborted).ConfigureAwait(false);
        if (body is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status413PayloadTooLarge, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
            return;
        }

        LoginExchangeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<LoginExchangeRequest>(body, FurionJsonSerializer.PlatformOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException)
        {
            request = null;
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Code))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, FurionAuthenticationErrorCodes.InvalidRequest).ConfigureAwait(false);
            return;
        }

        var login = context.RequestServices.GetRequiredService<FurionExternalLoginExchangeStore>().Take(provider, request.Code);
        if (login is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, FurionAuthenticationErrorCodes.ExchangeInvalid).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        await context.Response.WriteAsJsonAsync(login, FurionJsonSerializer.PlatformOptions, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// 校验并规范化登录完成后的站内跳转地址
    /// </summary>
    /// <param name="value">调用方传入的跳转地址</param>
    /// <param name="returnTo">规范化后的站内路径，未指定时为空</param>
    /// <returns>地址为空或是安全站内绝对路径时返回真</returns>
    internal static bool TryNormalizeReturnTo(string? value, out string? returnTo)
    {
        returnTo = null;
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (value.Length > 2048
            || value[0] != '/'
            || value.StartsWith("//", StringComparison.Ordinal)
            || value.Contains('\\')
            || value.Contains('#')
            || value.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character)))
        {
            return false;
        }

        returnTo = value;
        return true;
    }

    /// <summary>
    /// 在跳转地址上附加提供方与一次性完成码
    /// </summary>
    /// <param name="returnTo">站内跳转地址</param>
    /// <param name="provider">认证方式插件标识</param>
    /// <param name="code">一次性完成码</param>
    /// <returns>附带完成码的跳转地址</returns>
    private static string AppendQuery(string returnTo, string provider, string code)
    {
        var separator = returnTo.Contains('?')
            ? (returnTo.EndsWith('?') || returnTo.EndsWith('&') ? string.Empty : "&")
            : "?";
        return returnTo
            + separator
            + "provider=" + Uri.EscapeDataString(provider)
            + "&code=" + Uri.EscapeDataString(code);
    }

    /// <summary>
    /// 把登录结果映射为 HTTP 响应体
    /// </summary>
    /// <remarks>
    /// 主体缺少用户名声明时按认证方式故障回写 502。
    /// </remarks>
    /// <param name="principal">认证方式返回的已认证主体</param>
    /// <param name="tokens">认证方式返回的令牌对</param>
    /// <returns>HTTP 响应体，用户名缺失时为空</returns>
    private static FurionLoginResponse? MapLoginBody(ClaimsPrincipal principal, FurionTokenPair tokens)
    {
        var username = principal.FindFirstValue(ClaimTypes.Name);
        if (string.IsNullOrWhiteSpace(username))
        {
            return null;
        }

        return new FurionLoginResponse(
            tokens,
            username,
            principal.GetDisplayName() ?? username,
            [.. principal.FindAll(ClaimTypes.Role).Select(static claim => claim.Value)]);
    }

    /// <summary>
    /// 把认证成功结果映射为 HTTP 响应体
    /// </summary>
    /// <remarks>
    /// 主体或令牌对缺失时按认证方式故障回写 502。
    /// </remarks>
    /// <param name="result">原生认证结果</param>
    /// <returns>HTTP 响应体，结果不完整时为空</returns>
    private static FurionLoginResponse? ResolveLoginBody(AuthenticateResult result)
        => result.Principal is { } principal
            && FurionProviderAuthenticationHandler.ResolveTokens(result.Properties) is { } tokens
            ? MapLoginBody(principal, tokens)
            : null;

    /// <summary>
    /// 经原生认证服务驱动一次插件认证方式调用
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="request">调用描述</param>
    /// <returns>原生认证结果</returns>
    private static Task<AuthenticateResult> AuthenticateProviderAsync(HttpContext context, FurionProviderAuthenticationRequest request)
    {
        context.Items[FurionProviderAuthenticationHandler.AuthenticationRequestItemKey] = request;
        return context.AuthenticateAsync(FurionDefaults.ProviderAuthenticationScheme);
    }

    /// <summary>
    /// 写出认证失败响应
    /// </summary>
    /// <remarks>
    /// 插件调用故障按处理器带回的状态码与错误码回写，其余认证失败回 401。
    /// 请求已中止时不再回写。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="result">原生认证结果</param>
    private static Task WriteAuthenticationFailureAsync(HttpContext context, AuthenticateResult result)
    {
        if (context.RequestAborted.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        FurionProviderAuthenticationHandler.TryResolveFailure(result, out var statusCode, out var code);
        return WriteErrorAsync(context, statusCode, code);
    }

    /// <summary>
    /// 按插件标识解析认证方式
    /// </summary>
    /// <remarks>
    /// 只从当前请求的插件作用域解析，不读取插件根容器。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="providerId">插件标识</param>
    /// <returns>认证方式，解析不到或标识为空时返回空</returns>
    internal static IFurionAuthenticationScheme? ResolveScheme(HttpContext context, string? providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            return null;
        }

        return context.RequestServices is FurionRequestServiceProvider requestServices
            && requestServices.ResolvePluginService(providerId, typeof(IFurionAuthenticationScheme)) is IFurionAuthenticationScheme scopedScheme
            ? scopedScheme
            : null;
    }

    /// <summary>
    /// 解析本请求的签发授权
    /// </summary>
    /// <remarks>
    /// 授权实例随请求作用域释放。
    /// 宿主没有登记时返回空，认证方式调用按无授权处理，签发端失败关闭。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>本请求的签发授权，未登记时为空</returns>
    internal static FurionAuthenticationGrantAccessor? ResolveGrantAccessor(HttpContext context) =>
        context.RequestServices.GetService<FurionAuthenticationGrantAccessor>();

    /// <summary>
    /// 组装认证方式上下文
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="providerId">插件标识</param>
    /// <param name="redirectUri">回调地址，非跳转流程为空</param>
    /// <param name="codeChallenge">PKCE 代码挑战，发起跳转时使用，默认空</param>
    /// <param name="codeVerifier">PKCE 代码校验串，回调时使用，默认空</param>
    /// <returns>认证方式上下文</returns>
    internal static FurionAuthenticationContext BuildContext(HttpContext context, string providerId, string? redirectUri = null, string? codeChallenge = null, string? codeVerifier = null)
        => new(context, providerId, context.GetFurionTenant()?.TenantId, redirectUri, codeChallenge, codeVerifier);

    /// <summary>
    /// 生成 PKCE 代码校验串
    /// </summary>
    /// <returns>URL 安全的随机校验串</returns>
    private static string CreateCodeVerifier() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// 由校验串计算 PKCE S256 挑战
    /// </summary>
    /// <param name="codeVerifier">代码校验串</param>
    /// <returns>URL 安全的挑战串</returns>
    private static string CreateCodeChallenge(string codeVerifier) => Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(codeVerifier)));

    /// <summary>
    /// Base64 URL 安全编码
    /// </summary>
    /// <param name="bytes">原始字节</param>
    /// <returns>去掉填充的 URL 安全字符串</returns>
    private static string Base64UrlEncode(byte[] bytes) => Base64Url.EncodeToString(bytes);

    /// <summary>
    /// 拼接回调地址
    /// </summary>
    /// <remarks>
    /// 配置了公共基地址时固定用公共基地址，否则只接受本机回环请求。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="providerId">插件标识</param>
    /// <returns>回调地址，无法安全确定时为空</returns>
    internal static string? BuildCallbackUri(HttpContext context, string providerId)
    {
        var options = context.RequestServices.GetRequiredService<FurionOptions>();
        string baseUrl;
        if (!string.IsNullOrWhiteSpace(options.RequestSecurity.AuthenticationCallbackBaseUrl))
        {
            baseUrl = options.RequestSecurity.AuthenticationCallbackBaseUrl.TrimEnd('/');
        }
        else
        {
            var host = context.Request.Host;
            if (host.Host.Length == 0
                || (!string.Equals(host.Host, FurionLoopbackAddress.LocalHost, StringComparison.OrdinalIgnoreCase)
                    && !(IPAddress.TryParse(host.Host, out var address) && IPAddress.IsLoopback(address))))
            {
                return null;
            }

            baseUrl = context.Request.Scheme + "://" + host;
        }

        return baseUrl + context.Request.PathBase + FurionDefaults.AuthenticationPath(options.RoutePrefix, "/" + Uri.EscapeDataString(providerId) + "/callback");
    }

    /// <summary>
    /// 拼接防伪绑定 Cookie 的路径
    /// </summary>
    /// <remarks>
    /// 路径必须包含宿主请求基址，否则宿主挂在子路径下时 Cookie 不回传。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>以斜杠开头的 Cookie 路径</returns>
    internal static string BuildBindingCookiePath(HttpContext context, string routePrefix) =>
        (context.Request.PathBase + new PathString(FurionDefaults.AuthenticationPath(routePrefix))).Value!;

    /// <summary>
    /// 防伪绑定 Cookie 是否须安全传输
    /// </summary>
    /// <remarks>
    /// 回调基地址用 HTTPS 时也强制安全传输。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="options">大脑配置</param>
    /// <returns>必须安全传输返回真</returns>
    private static bool RequiresSecureCookie(HttpContext context, FurionOptions options) =>
        context.Request.IsHttps || IsHttpsBaseUrl(options.RequestSecurity.AuthenticationCallbackBaseUrl);

    /// <summary>
    /// 判断回调基地址是否为 HTTPS
    /// </summary>
    /// <param name="baseUrl">回调基地址，未配置时为空</param>
    /// <returns>声明为 HTTPS 返回真</returns>
    private static bool IsHttpsBaseUrl(string? baseUrl) =>
        baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    /// <summary>
    /// 读取认证入口边界日志记录器
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>日志记录器</returns>
    internal static ILogger BoundaryLogger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(FurionLogCategories.Security);

    /// <summary>
    /// 读取有上限的请求体
    /// </summary>
    /// <remarks>
    /// 超过上限返回空，由调用方回写 413。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>请求体字节，超过上限时为空</returns>
    private static async Task<byte[]?> ReadBoundedBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength is > MaxCredentialBodyBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var scratch = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            long total = 0;
            int read;
            while ((read = await request.Body.ReadAsync(scratch.AsMemory(0, scratch.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxCredentialBodyBytes)
                {
                    return null;
                }

                buffer.Write(scratch, 0, read);
            }

            return buffer.ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>
    /// 写出插件边界调用失败响应
    /// </summary>
    /// <remarks>
    /// 超时回写 504，业务异常保留业务状态码与业务码，其余故障回写 502。
    /// 守卫取消且请求已断开时不回写，未断开时按后备状态码与后备错误码回写。
    /// 插件异常不向调用方抛出。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="outcome">守卫结局</param>
    /// <param name="fallbackStatusCode">其余失败的后备状态码</param>
    /// <param name="fallbackCode">其余失败的后备错误码</param>
    /// <param name="providerPluginId">失败请求的提供方插件标识，默认空表示无法归因</param>
    private static Task WriteGuardFailureAsync(HttpContext context, FurionPluginGuardOutcome outcome, int fallbackStatusCode, string fallbackCode, string? providerPluginId = null)
    {
        if (outcome.Status == FurionPluginGuardStatus.Canceled && context.RequestAborted.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        var (statusCode, code) = ResolveGuardFailure(outcome, fallbackStatusCode, fallbackCode, providerPluginId);
        return WriteErrorAsync(context, statusCode, code);
    }

    /// <summary>
    /// 取守卫失败对应的状态码与错误码
    /// </summary>
    /// <remarks>
    /// 超时回写 504。
    /// 提供方业务异常保留业务码并补全命名空间，不得按提供方故障回写。
    /// 提供方其余故障回写 502，守卫取消回退到后备状态码与后备错误码。
    /// </remarks>
    /// <param name="outcome">守卫结局</param>
    /// <param name="fallbackStatusCode">后备状态码</param>
    /// <param name="fallbackCode">后备错误码</param>
    /// <param name="providerPluginId">失败请求的提供方插件标识，默认空表示无法归因</param>
    /// <returns>状态码与错误码</returns>
    internal static (int StatusCode, string Code) ResolveGuardFailure(FurionPluginGuardOutcome outcome, int fallbackStatusCode, string fallbackCode, string? providerPluginId = null)
        => outcome.Status switch
        {
            FurionPluginGuardStatus.TimedOut => (StatusCodes.Status504GatewayTimeout, FurionDefaults.WatchdogTimeoutCode),
            FurionPluginGuardStatus.Faulted when outcome.Exception is FurionException business => (FurionProblemResponse.ResolveStatusCode(business), FurionErrorCodes.Resolve(providerPluginId, business)),
            FurionPluginGuardStatus.Faulted => (StatusCodes.Status502BadGateway, FurionAuthenticationErrorCodes.ProviderFaulted),
            _ => (fallbackStatusCode, fallbackCode)
        };

    /// <summary>
    /// 禁止缓存认证响应
    /// </summary>
    /// <remarks>
    /// 响应可能携带令牌或用户声明，不得进入共享缓存与浏览器历史。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    internal static void ApplyNoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
    }

    /// <summary>
    /// 写出统一错误信封
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="statusCode">状态码</param>
    /// <param name="code">错误码</param>
    private static Task WriteErrorAsync(HttpContext context, int statusCode, string code)
        => FurionProblemResponse.WriteAsync(context, statusCode, code, cancellationToken: context.RequestAborted);

    /// <summary>
    /// 令牌续期的请求体
    /// </summary>
    /// <remarks>
    /// 请求体只带一个刷新令牌。
    /// 请求体非法或刷新令牌为空时回写 authentication.invalid_request。
    /// </remarks>
    private sealed class RefreshTokenRequest
    {
        /// <summary>
        /// 刷新令牌
        /// </summary>
        public string? RefreshToken { get; init; }
    }

    /// <summary>
    /// 登录完成码兑换请求体
    /// </summary>
    private sealed class LoginExchangeRequest
    {
        /// <summary>
        /// 一次性完成码
        /// </summary>
        public string? Code { get; init; }
    }
}
