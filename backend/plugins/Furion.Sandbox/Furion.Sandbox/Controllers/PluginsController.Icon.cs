// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using System.Collections.Frozen;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的图标读取成员
/// </summary>
public sealed partial class PluginsController
{
    /// <summary>
    /// 图标文件字节上限，1 MiB
    /// </summary>
    private const long MaxIconBytes = 1024 * 1024;

    /// <summary>
    /// 图标扩展名与内容类型
    /// </summary>
    private static readonly FrozenDictionary<string, string> s_iconContentTypes = new Dictionary<string, string>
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
    /// 读取插件图标
    /// </summary>
    /// <remarks>
    /// 只读清单声明的图标文件。
    /// 插件未声明图标、文件缺失、超过上限或路径越界时返回 404。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <returns>图标文件，读取不到时为 404</returns>
    [HttpGet("{id}/icon")]
    public IActionResult Icon(string id)
    {
        var record = administration.Find(id);
        if (record is null || !TryResolveIconFile(record.InstallPath, record.Manifest.Icon, out var path, out var contentType))
        {
            return new NotFoundResult();
        }

        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new NotFoundResult();
        }

        httpContextAccessor.HttpContext?.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return new FileStreamResult(stream, contentType);
    }

    /// <summary>
    /// 解析图标文件路径
    /// </summary>
    /// <remarks>
    /// 只接受安装目录内的图片文件。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <param name="path">图标文件完整路径</param>
    /// <param name="contentType">图标内容类型</param>
    /// <returns>解析成功返回真</returns>
    internal static bool TryResolveIconFile(string? installPath, string? icon, out string path, out string contentType)
    {
        path = string.Empty;
        contentType = string.Empty;
        if (string.IsNullOrWhiteSpace(installPath) || string.IsNullOrWhiteSpace(icon))
        {
            return false;
        }

        if (icon.StartsWith('/') || icon.StartsWith('\\') || icon.Contains('\\') || icon.Contains(':')
            || icon.Split('/').Any(static segment => segment.Length == 0 || segment is "." or ".."))
        {
            return false;
        }

        if (!s_iconContentTypes.TryGetValue(Path.GetExtension(icon), out var resolved))
        {
            return false;
        }

        var root = Path.GetFullPath(installPath);
        var full = Path.GetFullPath(Path.Combine(root, icon));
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
        contentType = resolved;
        return true;
    }
}
