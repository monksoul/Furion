// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Web.Pipeline;
using System.Globalization;
using System.Security.Cryptography;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用签名协议
/// </summary>
/// <remarks>
/// 出站签名和入站验签用同一套规则。
/// 签名是 HMAC-SHA256 小写十六进制，取值以 <c>sha256=</c> 开头。
/// </remarks>
internal static class FurionPluginCallProtocol
{
    /// <summary>
    /// 空请求体摘要
    /// </summary>
    /// <remarks>
    /// 空串的 SHA-256 小写十六进制。
    /// </remarks>
    internal const string EmptyBodySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>
    /// 拼接规范化载荷
    /// </summary>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <param name="tenantId">租户标识，无租户时为空串</param>
    /// <param name="depth">调用链深度文本</param>
    /// <param name="timestamp">时间戳文本</param>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="method">HTTP 方法</param>
    /// <param name="pathAndQuery">路径与查询串</param>
    /// <param name="bodySha256">请求体摘要小写十六进制</param>
    /// <returns>规范化载荷</returns>
    internal static string BuildPayload(string callerPluginId, string tenantId, string depth, string timestamp, string nonce, string method, string pathAndQuery, string bodySha256)
        => callerPluginId + "\n" + tenantId + "\n" + depth + "\n" + timestamp + "\n" + nonce + "\n" + method + "\n" + pathAndQuery + "\n" + bodySha256;

    /// <summary>
    /// 计算插件调用签名
    /// </summary>
    /// <param name="key">调用方签名密钥</param>
    /// <param name="payload">规范化载荷</param>
    /// <returns>签名头取值</returns>
    internal static string Sign(byte[] key, string payload)
    {
        var hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload));
        return FurionDefaults.PluginCallSignaturePrefix + Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// 计算出站请求体摘要
    /// </summary>
    /// <param name="content">请求体，空表示无请求体</param>
    /// <param name="maxBodyBytes">请求体字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>小写十六进制摘要</returns>
    /// <exception cref="FurionPluginEndpointException">请求体超过上限或缓冲失败时抛出</exception>
    internal static async Task<string> ComputeBodySha256Async(HttpContent? content, long maxBodyBytes, CancellationToken cancellationToken)
    {
        if (content is null)
        {
            return EmptyBodySha256;
        }

        if (content.Headers.ContentLength is { } length && length > maxBodyBytes)
        {
            throw FurionPluginEndpointException.BodyTooLarge(maxBodyBytes);
        }

        try
        {
            await content.LoadIntoBufferAsync(maxBodyBytes, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw FurionPluginEndpointException.BodyTooLarge(maxBodyBytes);
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        return await HashAsync(stream, cancellationToken);
    }

    /// <summary>
    /// 计算入站请求体摘要
    /// </summary>
    /// <remarks>
    /// 算完摘要后读取位置复位，端点仍可照常读取请求体。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="maxBodyBytes">请求体字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>小写十六进制摘要与是否超限</returns>
    /// <exception cref="ArgumentNullException">请求为空时抛出</exception>
    internal static async Task<(string Hash, bool TooLarge)> ComputeRequestSha256Async(HttpRequest request, long maxBodyBytes, CancellationToken cancellationToken)
    {
        var (digest, tooLarge) = await FurionRequestBodyDigest.ComputeSha256Async(request, maxBodyBytes, cancellationToken).ConfigureAwait(false);
        return tooLarge ? (string.Empty, true) : (Convert.ToHexStringLower(digest), false);
    }

    /// <summary>
    /// 生成一次性随机串
    /// </summary>
    /// <returns>小写十六进制随机串</returns>
    internal static string CreateNonce()
    {
        Span<byte> buffer = stackalloc byte[FurionDefaults.PluginCallNonceBytes];
        RandomNumberGenerator.Fill(buffer);
        return Convert.ToHexStringLower(buffer);
    }

    /// <summary>
    /// 生成时间戳文本
    /// </summary>
    /// <param name="timeProvider">时钟</param>
    /// <returns>Unix 秒时间戳文本</returns>
    internal static string CreateTimestamp(TimeProvider timeProvider) => timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 校验目标插件标识
    /// </summary>
    /// <remarks>
    /// 只接受插件标识规则，分隔符、冒号和 <c>..</c> 段都不合法。
    /// </remarks>
    /// <param name="targetPluginId">目标插件标识</param>
    /// <returns>合法时返回真</returns>
    internal static bool IsValidTargetPluginId(string? targetPluginId) => FurionPluginIds.IsValid(targetPluginId);

    /// <summary>
    /// 计算数据流的 SHA-256 摘要
    /// </summary>
    /// <param name="stream">数据流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>小写十六进制摘要</returns>
    private static async Task<string> HashAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var scratch = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = await stream.ReadAsync(scratch.AsMemory(0, scratch.Length), cancellationToken)) > 0)
            {
                hasher.AppendData(scratch, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }

        return Convert.ToHexStringLower(hasher.GetHashAndReset());
    }
}
