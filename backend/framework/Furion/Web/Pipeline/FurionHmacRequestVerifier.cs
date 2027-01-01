// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Web.Pipeline;

/// <summary>
/// 请求签名校验的统一结果
/// </summary>
internal enum FurionHmacOutcome
{
    /// <summary>
    /// 校验通过
    /// </summary>
    Valid,

    /// <summary>
    /// 验签头缺失
    /// </summary>
    Missing,

    /// <summary>
    /// 验签头畸形
    /// </summary>
    Malformed,

    /// <summary>
    /// 时间戳超出受理窗口
    /// </summary>
    OutOfWindow,

    /// <summary>
    /// 签名所用令牌不是有效会话
    /// </summary>
    Unauthenticated,

    /// <summary>
    /// 请求体超过验签上限
    /// </summary>
    TooLarge,

    /// <summary>
    /// 签名与规范化载荷不符
    /// </summary>
    InvalidSignature,

    /// <summary>
    /// 随机串重放或容量已满
    /// </summary>
    Replay,

    /// <summary>
    /// 协议专属检查拒绝，错误码由结果携带
    /// </summary>
    ProtocolRejected
}

/// <summary>
/// 一次验签机械的结论
/// </summary>
/// <param name="Outcome">验签结论</param>
/// <param name="ErrorCode">协议专属检查给出的稳定错误码，空表示按结论映射</param>
internal readonly record struct FurionHmacVerification(FurionHmacOutcome Outcome, string? ErrorCode)
{
    /// <summary>
    /// 按结论创建不带专属错误码的结果
    /// </summary>
    /// <param name="outcome">验签结论</param>
    /// <returns>验签结果</returns>
    public static FurionHmacVerification From(FurionHmacOutcome outcome) => new(outcome, null);
}

/// <summary>
/// 验签请求头原文
/// </summary>
/// <param name="TimestampText">时间戳原文</param>
/// <param name="Nonce">随机串原文</param>
/// <param name="Signature">签名原文</param>
internal readonly record struct FurionHmacHeaders(string TimestampText, string Nonce, string Signature);

/// <summary>
/// 签名协议描述
/// </summary>
/// <remarks>
/// 线上格式保持冻结，头名与字段顺序不得改动。
/// </remarks>
internal sealed class FurionHmacProtocol
{
    /// <summary>
    /// 时间戳头名
    /// </summary>
    public required string TimestampHeader { get; init; }

    /// <summary>
    /// 随机串头名
    /// </summary>
    public required string NonceHeader { get; init; }

    /// <summary>
    /// 签名头名
    /// </summary>
    public required string SignatureHeader { get; init; }

    /// <summary>
    /// 签名算法前缀
    /// </summary>
    public required string SignaturePrefix { get; init; }

    /// <summary>
    /// 随机串合法性规则
    /// </summary>
    public required Func<string, bool> IsNonceValid { get; init; }

    /// <summary>
    /// 防重放窗口秒数
    /// </summary>
    public required int ReplayWindowSeconds { get; init; }

    /// <summary>
    /// 请求体字节上限
    /// </summary>
    public required long BodyLimit { get; init; }

    /// <summary>
    /// 构造规范化载荷
    /// </summary>
    public required Func<HttpContext, FurionHmacHeaders, string, string> BuildPayload { get; init; }

    /// <summary>
    /// 按规范化载荷校验签名
    /// </summary>
    public required Func<HttpContext, FurionHmacHeaders, string, bool> VerifySignature { get; init; }

    /// <summary>
    /// 请求体摘要之前的协议专属检查，空表示无
    /// </summary>
    /// <remarks>
    /// 返回空表示继续，返回带结论的结果即中止验签。
    /// </remarks>
    public Func<HttpContext, Task<FurionHmacVerification?>>? BeforeBodyAsync { get; init; }

    /// <summary>
    /// 随机串重放记录的键
    /// </summary>
    public required Func<HttpContext, FurionHmacHeaders, string> NonceKey { get; init; }

    /// <summary>
    /// 随机串重放记录的分区键
    /// </summary>
    public required Func<HttpContext, FurionHmacHeaders, string> Partition { get; init; }
}

/// <summary>
/// 请求签名校验的统一机械
/// </summary>
internal static class FurionHmacRequestVerifier
{
    /// <summary>
    /// 执行一次验签机械
    /// </summary>
    /// <remarks>
    /// 多个问题并存时返回最先命中的结论。
    /// 请求体超限与协议专属检查先于签名长度不符返回。
    /// 随机串保留两倍防重放窗口加一秒。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="protocol">签名协议描述</param>
    /// <param name="nonces">随机串重放记录</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>验签结论</returns>
    /// <exception cref="ArgumentNullException">上下文、协议描述、随机串记录或时钟为空时抛出</exception>
    public static async Task<FurionHmacVerification> VerifyAsync(HttpContext context, FurionHmacProtocol protocol,
        IFurionNonceStore nonces, TimeProvider timeProvider, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(nonces);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var requestHeaders = context.Request.Headers;
        if (!requestHeaders.TryGetValue(protocol.TimestampHeader, out var timestampValues)
            || !requestHeaders.TryGetValue(protocol.NonceHeader, out var nonceValues)
            || !requestHeaders.TryGetValue(protocol.SignatureHeader, out var signatureValues))
        {
            return FurionHmacVerification.From(FurionHmacOutcome.Missing);
        }

        var headers = new FurionHmacHeaders(timestampValues.ToString(), nonceValues.ToString(), signatureValues.ToString());
        if (!long.TryParse(headers.TimestampText, NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp)
            || !protocol.IsNonceValid(headers.Nonce)
            || !headers.Signature.StartsWith(protocol.SignaturePrefix, StringComparison.Ordinal))
        {
            return FurionHmacVerification.From(FurionHmacOutcome.Malformed);
        }

        var now = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        if (timestamp < now - protocol.ReplayWindowSeconds || timestamp > now + protocol.ReplayWindowSeconds)
        {
            return FurionHmacVerification.From(FurionHmacOutcome.OutOfWindow);
        }

        if (protocol.BeforeBodyAsync is { } beforeBody)
        {
            var rejected = await beforeBody(context).ConfigureAwait(false);
            if (rejected is { } rejection)
            {
                return rejection;
            }
        }

        var (bodyDigest, tooLarge) = await FurionRequestBodyDigest
            .ComputeSha256Async(context.Request, protocol.BodyLimit, cancellationToken).ConfigureAwait(false);
        if (tooLarge)
        {
            return FurionHmacVerification.From(FurionHmacOutcome.TooLarge);
        }

        if (headers.Signature.Length != protocol.SignaturePrefix.Length + 64)
        {
            return FurionHmacVerification.From(FurionHmacOutcome.Malformed);
        }

        var payload = protocol.BuildPayload(context, headers, Convert.ToHexStringLower(bodyDigest));
        if (!protocol.VerifySignature(context, headers, payload))
        {
            return FurionHmacVerification.From(FurionHmacOutcome.InvalidSignature);
        }

        var retentionSeconds = protocol.ReplayWindowSeconds > int.MaxValue / 2
            ? int.MaxValue
            : protocol.ReplayWindowSeconds * 2 + 1;
        return FurionHmacVerification.From(nonces.TryConsume(protocol.NonceKey(context, headers), retentionSeconds,
            protocol.Partition(context, headers)) ? FurionHmacOutcome.Replay : FurionHmacOutcome.Valid);
    }
}
