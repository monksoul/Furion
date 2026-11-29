// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包入口程序集签名摘要计算器
/// </summary>
/// <remarks>
/// 结果是 SHA-256 十六进制摘要。
/// 入口程序集分多层时，入口摘要覆盖全部层的文件。
/// </remarks>
internal static class FurionPackageEntryDigest
{
    /// <summary>
    /// 无字节顺序标记的 UTF-8 编码器
    /// </summary>
    private static readonly UTF8Encoding s_utf8NoBom = new(false);

    /// <summary>
    /// 计算包内容签名摘要
    /// </summary>
    /// <remarks>
    /// 清单文件不要传入，否则打包侧与验签侧的摘要不一致。
    /// 包内没有内容文件时对空文本取摘要。
    /// </remarks>
    /// <param name="files">包内每个内容文件的相对路径与内容读取器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>包内容摘要十六进制字符串</returns>
    /// <exception cref="ArgumentNullException">文件列表为空时抛出</exception>
    public static async Task<string> ComputePackageAsync(
        IReadOnlyList<KeyValuePair<string, Func<CancellationToken, Task<Stream>>>> files,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        var lines = new List<string>(files.Count);
        foreach (var (path, open) in files.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            await using var stream = await open(cancellationToken);
            var hex = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
            lines.Add(path.Replace('\\', '/') + ":" + hex);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var payload = s_utf8NoBom.GetBytes(string.Join('\n', lines));
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    /// <summary>
    /// 计算入口程序集的签名摘要
    /// </summary>
    /// <param name="files">入口程序集文件的相对路径与内容读取器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>入口摘要十六进制字符串</returns>
    /// <exception cref="ArgumentNullException">文件列表为 null 时抛出</exception>
    /// <exception cref="ArgumentException">文件列表为空时抛出</exception>
    public static async Task<string> ComputeAsync(
        IReadOnlyList<KeyValuePair<string, Func<CancellationToken, Task<Stream>>>> files,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw new ArgumentException("Entry file set must not be empty.", nameof(files));
        }

        var ordered = files.OrderBy(static pair => pair.Key, StringComparer.Ordinal).ToArray();
        if (ordered.Length == 1)
        {
            await using var single = await ordered[0].Value(cancellationToken);
            return Convert.ToHexString(await SHA256.HashDataAsync(single, cancellationToken));
        }

        var lines = new List<string>(ordered.Length);
        foreach (var (path, open) in ordered)
        {
            await using var stream = await open(cancellationToken);
            var hex = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
            lines.Add(path + ":" + hex);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var payload = s_utf8NoBom.GetBytes(string.Join('\n', lines));
        return Convert.ToHexString(SHA256.HashData(payload));
    }
}
