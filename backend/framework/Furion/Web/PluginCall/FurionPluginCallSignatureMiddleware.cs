// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using System.Globalization;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用验签中间件
/// </summary>
/// <remarks>
/// 对插件公开路由验签，签名用插件调用密钥，线上格式保持冻结。
/// 缺头、畸形、过期、重放、超深或签名不符返回 401，请求体超限返回 413。
/// 调用方不在端点声明清单内也返回 401，验签通过后身份写入当前请求。
/// </remarks>
internal sealed class FurionPluginCallSignatureMiddleware
{
    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化插件调用验签中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="timeProvider">时钟，默认空时使用系统时钟</param>
    /// <exception cref="ArgumentNullException">后续请求委托为空时抛出</exception>
    public FurionPluginCallSignatureMiddleware(RequestDelegate next, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 执行验签并续行
    /// </summary>
    /// <remarks>
    /// 白名单未声明的调用方直接拒绝，不读取请求体。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="key">插件调用密钥</param>
    /// <param name="nonces">插件互调专用的随机串重放记录</param>
    /// <param name="depth">调用链深度</param>
    /// <param name="options">大脑配置</param>
    /// <exception cref="ArgumentNullException">上下文、密钥、随机串、深度或配置为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context, FurionPluginCallKey key, FurionPluginCallNonceStore nonces, FurionPluginCallDepth depth, FurionOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(nonces);
        ArgumentNullException.ThrowIfNull(depth);
        ArgumentNullException.ThrowIfNull(options);
        var endpoint = context.GetEndpoint();
        var metadata = endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
        var forced = metadata?.RequiresPluginCaller is true;
        if (!forced && !IsPluginCallRoute(context, endpoint, options.RoutePrefix))
        {
            await _next(context);
            return;
        }

        var headers = context.Request.Headers;
        var hasCaller = headers.TryGetValue(FurionDefaults.PluginCallCallerHeader, out var callerValues);
        var hasTimestamp = headers.TryGetValue(FurionDefaults.PluginCallTimestampHeader, out _);
        var hasNonce = headers.TryGetValue(FurionDefaults.PluginCallNonceHeader, out _);
        var hasSignature = headers.TryGetValue(FurionDefaults.PluginCallSignatureHeader, out _);
        var hasDepth = headers.TryGetValue(FurionDefaults.PluginCallDepthHeader, out var depthValues);
        if (!hasCaller || !hasTimestamp || !hasNonce || !hasSignature || !hasDepth)
        {
            if (hasCaller || hasTimestamp || hasNonce || hasSignature || hasDepth)
            {
                await WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallMissing, "The interop headers are incomplete.");
                return;
            }

            if (forced)
            {
                await WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallMissing, "This endpoint only accepts verified plugin interop callers.");
                return;
            }

            await _next(context);
            return;
        }

        var caller = callerValues.ToString();
        var depthText = depthValues.ToString();
        if (!FurionPluginIds.IsValid(caller)
            || !int.TryParse(depthText, NumberStyles.None, CultureInfo.InvariantCulture, out var requestDepth)
            || requestDepth < 1)
        {
            await WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallMissing, "The interop headers are malformed.");
            return;
        }

        var tenant = headers.TryGetValue(FurionDefaults.TenantHeaderName, out var tenantValues) ? tenantValues.ToString() : string.Empty;
        var effectiveDepth = 0;
        var protocol = new FurionHmacProtocol
        {
            TimestampHeader = FurionDefaults.PluginCallTimestampHeader,
            NonceHeader = FurionDefaults.PluginCallNonceHeader,
            SignatureHeader = FurionDefaults.PluginCallSignatureHeader,
            SignaturePrefix = FurionDefaults.PluginCallSignaturePrefix,
            IsNonceValid = static nonce => nonce.Length == FurionDefaults.PluginCallNonceBytes * 2,
            ReplayWindowSeconds = FurionDefaults.PluginCallReplayWindowSeconds,
            BodyLimit = options.PluginCall.EndpointClientMaxBodyBytes,
            BuildPayload = (requestContext, requestHeaders, bodySha256) => FurionPluginCallProtocol.BuildPayload(
                caller, tenant, depthText, requestHeaders.TimestampText, requestHeaders.Nonce,
                requestContext.Request.Method,
                requestContext.Request.PathBase.ToUriComponent() + requestContext.Request.Path.ToUriComponent() + requestContext.Request.QueryString.Value,
                bodySha256),
            VerifySignature = (_, requestHeaders, payload) => key.Verify(caller, payload, requestHeaders.Signature),
            BeforeBodyAsync = _ =>
            {
                effectiveDepth = Math.Max(requestDepth, depth.Current + 1);
                FurionHmacVerification? rejection = null;
                if (effectiveDepth > options.PluginCall.MaxDepth)
                {
                    rejection = new FurionHmacVerification(FurionHmacOutcome.ProtocolRejected, FurionRequestErrorCodes.PluginCallDepthExceeded);
                }
                else if (metadata?.InteropCallers is { Count: > 0 } allowed && !allowed.Contains(caller, StringComparer.Ordinal))
                {
                    rejection = new FurionHmacVerification(FurionHmacOutcome.ProtocolRejected, FurionRequestErrorCodes.PluginCallDenied);
                }

                return Task.FromResult(rejection);
            },
            NonceKey = (_, requestHeaders) => "caller:" + caller + ":" + requestHeaders.Nonce,
            Partition = (_, _) => caller
        };

        var verification = await FurionHmacRequestVerifier
            .VerifyAsync(context, protocol, nonces, _timeProvider, context.RequestAborted)
            .ConfigureAwait(false);
        if (verification.Outcome != FurionHmacOutcome.Valid)
        {
            await WriteVerificationErrorAsync(context, verification);
            return;
        }

        if (metadata?.InteropCallers is { Count: > 0 } allowed && !allowed.Contains(caller, StringComparer.Ordinal))
        {
            await WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallDenied, "The verified caller is not declared in the interop caller list of this endpoint.");
            return;
        }

        context.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature(caller, tenant.Length == 0 ? null : tenant));
        using var scope = depth.Enter(effectiveDepth);
        await _next(context);
    }

    /// <summary>
    /// 判定是否插件调用路由
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="endpoint">目标端点，空表示未命中路由</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>是插件调用路由时返回真</returns>
    private static bool IsPluginCallRoute(HttpContext context, Endpoint? endpoint, string routePrefix)
        => endpoint?.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not null || context.Request.Path.StartsWithSegments(routePrefix);

    /// <summary>
    /// 按验签结论写入错误响应
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="verification">验签结论</param>
    private static Task WriteVerificationErrorAsync(HttpContext context, FurionHmacVerification verification)
    {
        if (verification.ErrorCode == FurionRequestErrorCodes.PluginCallDepthExceeded)
        {
            return WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallDepthExceeded,
                "The interop call chain exceeds the configured depth limit.");
        }

        if (verification.ErrorCode == FurionRequestErrorCodes.PluginCallDenied)
        {
            return WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallDenied,
                "The claimed caller is not declared in the interop caller list of this endpoint.");
        }

        return verification.Outcome switch
        {
            FurionHmacOutcome.Missing => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallMissing,
                "The interop headers are incomplete."),
            FurionHmacOutcome.Malformed => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallMissing,
                "The interop headers are malformed."),
            FurionHmacOutcome.OutOfWindow => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallReplay,
                "The request is outside the interop replay window."),
            FurionHmacOutcome.TooLarge => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallTooLarge,
                "The request body exceeds the signed body size limit.", StatusCodes.Status413PayloadTooLarge),
            FurionHmacOutcome.InvalidSignature => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallInvalid,
                "The interop signature does not match the canonical payload."),
            FurionHmacOutcome.Replay => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallReplay,
                "The interop nonce has already been used inside the replay window."),
            _ => WriteErrorAsync(context, FurionRequestErrorCodes.PluginCallInvalid,
                "The interop request was rejected.")
        };
    }

    /// <summary>
    /// 写入插件调用错误响应
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">错误消息</param>
    /// <param name="statusCode">HTTP 状态码，默认 401</param>
    private static Task WriteErrorAsync(HttpContext context, string code, string message, int statusCode = StatusCodes.Status401Unauthorized)
    {
        var reason = code switch
        {
            FurionRequestErrorCodes.PluginCallReplay => "call_replay",
            FurionRequestErrorCodes.PluginCallDepthExceeded => "call_depth",
            FurionRequestErrorCodes.PluginCallTooLarge => "call_too_large",
            FurionRequestErrorCodes.PluginCallInvalid => "call_signature",
            FurionRequestErrorCodes.PluginCallDenied => "caller_denied",
            _ => "call_missing"
        };
        var securityLogger = context.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.Security);
        var caller = context.Request.Headers.TryGetValue(FurionDefaults.PluginCallCallerHeader, out var callerHeader) ? callerHeader.ToString() : null;
        FurionSecurityAudit.Denied(reason, caller, $"path={context.Request.Path.Value}, code={code}", securityLogger);
        return FurionProblemResponse.WriteAsync(context, statusCode, code, detail: message, cancellationToken: context.RequestAborted);
    }
}
