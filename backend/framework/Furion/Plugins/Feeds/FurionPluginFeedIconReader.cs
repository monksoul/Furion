// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包图标读取器
/// </summary>
/// <remarks>
/// 只读取清单声明的图标文件。
/// 图标最大 1 MiB，扩展名限定为常见图片格式。
/// </remarks>
internal static class FurionPluginFeedIconReader
{
    /// <summary>
    /// 图标文件字节上限，1 MiB
    /// </summary>
    internal const int MaxIconBytes = 1024 * 1024;

    /// <summary>
    /// 图标扩展名与内容类型
    /// </summary>
    private static readonly FrozenDictionary<string, string> s_contentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".ico"] = "image/x-icon",
        [".bmp"] = "image/bmp"
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 支持的图标内容类型
    /// </summary>
    private static readonly FrozenSet<string> s_allowedContentTypes =
        s_contentTypes.Values.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 从插件包读取图标
    /// </summary>
    /// <param name="packageStream">插件包读取流</param>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图标，路径、条目或归档不可读时为空</returns>
    internal static async Task<FurionPluginFeedIcon?> ReadAsync(
        Stream packageStream,
        string? icon,
        CancellationToken cancellationToken)
    {
        if (!TryResolve(icon, out var path, out var contentType))
        {
            return null;
        }

        try
        {
            using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: true);
            var entry = archive.GetEntry(path);
            if (entry is null || entry.Length <= 0 || entry.Length > MaxIconBytes)
            {
                return null;
            }

            var content = new byte[(int)entry.Length];
            await using var stream = entry.Open();
            await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
            return new FurionPluginFeedIcon(content, contentType);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// 校验图标相对路径
    /// </summary>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <param name="path">规范化后的归档条目路径</param>
    /// <param name="contentType">图标内容类型</param>
    /// <returns>路径合法时为真</returns>
    internal static bool TryResolve(string? icon, out string path, out string contentType)
    {
        path = string.Empty;
        contentType = string.Empty;
        if (string.IsNullOrWhiteSpace(icon))
        {
            return false;
        }

        if (icon.StartsWith('/') || icon.StartsWith('\\') || icon.Contains('\\') || icon.Contains(':'))
        {
            return false;
        }

        var segments = icon.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                return false;
            }
        }

        if (!s_contentTypes.TryGetValue(Path.GetExtension(icon), out var resolved))
        {
            return false;
        }

        path = string.Join('/', segments);
        contentType = resolved;
        return true;
    }

    /// <summary>
    /// 判断内容类型是否受支持
    /// </summary>
    /// <param name="contentType">内容类型</param>
    /// <returns>受支持时为真</returns>
    internal static bool IsAllowedContentType(string? contentType) =>
        contentType is not null && s_allowedContentTypes.Contains(contentType);
}
