// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using System.Security.Cryptography;

namespace Furion.Web.Pipeline;

/// <summary>
/// 请求签名中间件
/// </summary>
/// <remarks>
/// 对清单声明 <c>integrity</c> 的端点验签，密钥是请求头 Bearer 令牌。
/// 令牌必须是已认证会话，缺头、畸形、过期、重放或签名不符返回 401。
/// 请求体超限返回 413，开关关闭或端点未声明时直接放行。
/// </remarks>
internal sealed class FurionRequestSignatureMiddleware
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
    /// 初始化请求签名中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="timeProvider">时钟，默认空时使用系统时钟</param>
    /// <exception cref="ArgumentNullException">后续请求委托为空时抛出</exception>
    public FurionRequestSignatureMiddleware(RequestDelegate next, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 执行验签并续行
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="options">大脑配置</param>
    /// <param name="nonces">请求签名专用的随机串重放记录</param>
    /// <exception cref="ArgumentNullException">上下文、配置或随机串记录为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context, FurionOptions options, FurionRequestSignatureNonceStore nonces)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(nonces);
        if (!options.RequestSecurity.RequireSignature || context.GetEndpoint()?.Metadata.GetMetadata<FurionRequestSignatureMetadata>() is null)
        {
            await _next(context);
            return;
        }

        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith(FurionDefaults.BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            await WriteErrorAsync(context, FurionRequestErrorCodes.SignatureMissing, "A Bearer token is required to sign the request.");
            return;
        }

        var token = authorization[FurionDefaults.BearerPrefix.Length..].Trim();
        if (token.Length == 0)
        {
            await WriteErrorAsync(context, FurionRequestErrorCodes.SignatureMissing, "A Bearer token is required to sign the request.");
            return;
        }

        var verification = await FurionHmacRequestVerifier
            .VerifyAsync(context, CreateProtocol(options, token), nonces, _timeProvider, context.RequestAborted)
            .ConfigureAwait(false);
        if (verification.Outcome == FurionHmacOutcome.Valid)
        {
            await _next(context);
            return;
        }

        var (code, message, statusCode) = MapOutcome(verification.Outcome);
        await WriteErrorAsync(context, code, message, statusCode);
    }

    /// <summary>
    /// 构造请求签名协议描述
    /// </summary>
    /// <remarks>
    /// 载荷字段顺序与线上协议一致，不得改动。
    /// </remarks>
    /// <param name="options">大脑配置</param>
    /// <param name="token">Bearer 令牌，即签名密钥</param>
    /// <returns>协议描述</returns>
    private static FurionHmacProtocol CreateProtocol(FurionOptions options, string token) => new()
    {
        TimestampHeader = FurionDefaults.RequestSignatureTimestampHeader,
        NonceHeader = FurionDefaults.RequestSignatureNonceHeader,
        SignatureHeader = FurionDefaults.RequestSignatureHeader,
        SignaturePrefix = FurionDefaults.RequestSignaturePrefix,
        IsNonceValid = static nonce => nonce.Length is >= 8 and <= 64,
        ReplayWindowSeconds = (int)options.RequestSecurity.SignatureReplayWindow.TotalSeconds,
        BodyLimit = FurionDefaults.MaxSignedBodyBytes,
        BuildPayload = static (context, headers, bodySha256) => BuildPayload(context, headers, bodySha256),
        VerifySignature = (_, headers, payload) => FixedTimeEquals(
            FurionDefaults.RequestSignaturePrefix + Convert.ToHexStringLower(
                HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(payload))),
            headers.Signature),
        BeforeBodyAsync = static async context =>
        {
            var authentication = await context.AuthenticateAsync(FurionDefaults.BearerAuthenticationScheme).ConfigureAwait(false);
            return authentication.Principal?.Identity?.IsAuthenticated == true
                ? null
                : FurionHmacVerification.From(FurionHmacOutcome.Unauthenticated);
        },
        NonceKey = static (_, headers) => "request:" + headers.Nonce,
        Partition = (_, _) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)))
    };

    /// <summary>
    /// 构造请求签名的规范化载荷
    /// </summary>
    /// <remarks>
    /// 字段顺序为时间戳、随机串、方法、主机、租户、内容类型、路径与查询串、请求体摘要。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="headers">验签请求头原文</param>
    /// <param name="bodySha256">请求体 SHA-256 小写十六进制</param>
    /// <returns>规范化载荷</returns>
    private static string BuildPayload(HttpContext context, FurionHmacHeaders headers, string bodySha256)
    {
        var tenant = context.Request.Headers.TryGetValue(FurionDefaults.TenantHeaderName, out var tenantValues)
            ? tenantValues.ToString()
            : string.Empty;
        var path = context.Request.PathBase.ToUriComponent() + context.Request.Path.ToUriComponent() + context.Request.QueryString.Value;
        return headers.TimestampText + "\n" + headers.Nonce + "\n" + context.Request.Method + "\n"
               + context.Request.Host.Value + "\n" + tenant + "\n" + (context.Request.ContentType ?? string.Empty) + "\n"
               + path + "\n" + bodySha256;
    }

    /// <summary>
    /// 按固定时间比较签名原文与期望值
    /// </summary>
    /// <param name="expected">期望的签名原文</param>
    /// <param name="signature">请求头里的签名原文</param>
    /// <returns>长度与内容都一致时返回真</returns>
    private static bool FixedTimeEquals(string expected, string signature) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature));

    /// <summary>
    /// 把验签结论映射为本协议的稳定错误码
    /// </summary>
    /// <param name="outcome">验签结论</param>
    /// <returns>错误码、错误消息与 HTTP 状态码</returns>
    private static (string Code, string Message, int StatusCode) MapOutcome(FurionHmacOutcome outcome) => outcome switch
    {
        FurionHmacOutcome.Missing => (FurionRequestErrorCodes.SignatureMissing,
            "The X-Furion-Timestamp, X-Furion-Nonce and X-Furion-Signature headers are required.", StatusCodes.Status401Unauthorized),
        FurionHmacOutcome.Malformed => (FurionRequestErrorCodes.SignatureMissing,
            "The integrity headers are malformed.", StatusCodes.Status401Unauthorized),
        FurionHmacOutcome.OutOfWindow => (FurionRequestErrorCodes.SignatureReplay,
            "The request is outside the replay window.", StatusCodes.Status401Unauthorized),
        FurionHmacOutcome.Unauthenticated => (FurionRequestErrorCodes.SignatureUnauthenticated,
            "The Bearer token must be an authenticated session before the integrity signature is verified.", StatusCodes.Status401Unauthorized),
        FurionHmacOutcome.TooLarge => (FurionRequestErrorCodes.SignatureTooLarge,
            "The request body exceeds the signed body size limit.", StatusCodes.Status413PayloadTooLarge),
        FurionHmacOutcome.InvalidSignature => (FurionRequestErrorCodes.SignatureInvalid,
            "The request signature does not match the canonical payload.", StatusCodes.Status401Unauthorized),
        _ => (FurionRequestErrorCodes.SignatureReplay,
            "The nonce has already been used inside the replay window, or the caller exceeded its nonce budget.", StatusCodes.Status401Unauthorized)
    };

    /// <summary>
    /// 写入验签错误响应并记录安全审计
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">错误消息</param>
    /// <param name="statusCode">HTTP 状态码，默认 401</param>
    private static Task WriteErrorAsync(HttpContext context, string code, string message, int statusCode = StatusCodes.Status401Unauthorized)
    {
        var reason = code switch
        {
            FurionRequestErrorCodes.SignatureReplay => "signature_replay",
            FurionRequestErrorCodes.SignatureInvalid => "signature_invalid",
            FurionRequestErrorCodes.SignatureTooLarge => "signature_too_large",
            FurionRequestErrorCodes.SignatureUnauthenticated => "signature_unauthenticated",
            _ => "signature_missing"
        };
        var securityLogger = context.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.Security);
        FurionSecurityAudit.Denied(reason, null, $"path={context.Request.Path.Value}, code={code}", securityLogger);
        return FurionProblemResponse.WriteAsync(context, statusCode, code, detail: message, cancellationToken: context.RequestAborted);
    }
}
