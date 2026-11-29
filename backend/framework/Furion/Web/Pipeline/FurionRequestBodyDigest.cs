// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Web.Pipeline;

/// <summary>
/// 请求体摘要
/// </summary>
/// <remarks>
/// 请求体超限即中止，读取位置复位后请求体照常供端点消费。
/// 摘要以原始字节返回，小写十六进制形式由调用方转换。
/// </remarks>
internal static class FurionRequestBodyDigest
{
    /// <summary>
    /// 计算请求体 SHA-256
    /// </summary>
    /// <param name="request">HTTP 请求</param>
    /// <param name="maxBodyBytes">请求体字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>摘要字节与是否超限，超限时摘要为空</returns>
    /// <exception cref="ArgumentNullException">请求为空时抛出</exception>
    public static async Task<(byte[] Hash, bool TooLarge)> ComputeSha256Async(HttpRequest request, long maxBodyBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ContentLength is > 0 && request.ContentLength > maxBodyBytes)
        {
            return ([], true);
        }

        request.EnableBuffering((int)Math.Clamp(maxBodyBytes, 1, int.MaxValue));
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var scratch = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long total = 0;
            int read;
            while ((read = await request.Body.ReadAsync(scratch.AsMemory(0, scratch.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBodyBytes)
                {
                    return ([], true);
                }

                hasher.AppendData(scratch, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
            request.Body.Position = 0;
        }

        return (hasher.GetHashAndReset(), false);
    }
}
