// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件清单图标的校验规则
/// </summary>
/// <remarks>
/// 图标最大 1 MiB，只接受常见图片扩展名。
/// 路径必须是插件包或安装目录内的相对路径。
/// </remarks>
internal static class FurionPluginIconRules
{
    /// <summary>
    /// 图标文件字节上限，1 MiB
    /// </summary>
    internal const int MaxIconBytes = 1024 * 1024;

    /// <summary>
    /// 图标扩展名与内容类型
    /// </summary>
    private static readonly Dictionary<string, string> s_contentTypes = new(StringComparer.OrdinalIgnoreCase)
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
    };

    /// <summary>
    /// 支持的图标内容类型
    /// </summary>
    private static readonly HashSet<string> s_allowedContentTypes =
        new(s_contentTypes.Values, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 校验图标相对路径并取出内容类型
    /// </summary>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <param name="path">规范化后的归档条目路径</param>
    /// <param name="contentType">图标内容类型</param>
    /// <returns>路径合法且扩展名受支持时为真</returns>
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

    /// <summary>
    /// 解析安装目录内的图标文件
    /// </summary>
    /// <remarks>
    /// 只接受安装目录内存在且不超过 1 MiB 的图片文件。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <param name="path">图标文件完整路径</param>
    /// <param name="contentType">图标内容类型</param>
    /// <returns>解析成功返回真</returns>
    internal static bool TryResolveFile(string? installPath, string? icon, out string path, out string contentType)
    {
        path = string.Empty;
        contentType = string.Empty;
        if (string.IsNullOrWhiteSpace(installPath) || !TryResolve(icon, out var relativePath, out var resolvedContentType))
        {
            return false;
        }

        var root = Path.GetFullPath(installPath);
        var full = Path.GetFullPath(Path.Combine(root, relativePath));
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, comparison)
            || !File.Exists(full)
            || new FileInfo(full).Length > MaxIconBytes)
        {
            return false;
        }

        path = full;
        contentType = resolvedContentType;
        return true;
    }
}
