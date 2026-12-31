// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的图标读取成员
/// </summary>
public sealed partial class PluginsController
{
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
    /// 只接受安装目录内存在且不超过 1 MiB 的图片文件。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <param name="path">图标文件完整路径</param>
    /// <param name="contentType">图标内容类型</param>
    /// <returns>解析成功返回真</returns>
    internal static bool TryResolveIconFile(string? installPath, string? icon, out string path, out string contentType) =>
        FurionPluginIconRules.TryResolveFile(installPath, icon, out path, out contentType);
}
