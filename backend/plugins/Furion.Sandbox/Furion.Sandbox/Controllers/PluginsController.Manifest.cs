// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的清单查看成员
/// </summary>
public sealed partial class PluginsController
{
    /// <summary>
    /// 清单单个文件大小上限，512 KiB
    /// </summary>
    private const int MaxManifestFileBytes = 512 * 1024;

    /// <summary>
    /// 读取插件清单文件
    /// </summary>
    /// <remarks>
    /// 返回安装目录根级的基础清单和多语言覆盖文件原文。
    /// 单个文件超过 512 KiB 或不可读时跳过。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <returns>清单文件集合，没有插件记录为 404</returns>
    [HttpGet("{id}/manifest")]
    public IActionResult Manifest(string id)
    {
        var record = administration.Find(id);
        if (record is null)
        {
            return new NotFoundResult();
        }

        return new OkObjectResult(ReadManifest(record));
    }

    /// <summary>
    /// 读取插件安装目录中的清单文件
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>清单文件集合</returns>
    private FurionSandboxPluginManifest ReadManifest(FurionPluginRecord record)
    {
        var documents = new List<FurionSandboxPluginManifestDocument>();
        var root = record.InstallPath;
        if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
        {
            var baseName = FurionDefaults.ManifestFileName;
            var baseContent = ReadManifestFile(root, baseName);
            if (baseContent is not null)
            {
                documents.Add(new FurionSandboxPluginManifestDocument(baseName, null, baseContent));
            }

            foreach (var culture in manifestLocalizer.GetAvailableCultures(root))
            {
                var fileName = FurionDefaults.ManifestLocalizationPrefix + culture + ".json";
                var content = ReadManifestFile(root, fileName);
                if (content is not null)
                {
                    documents.Add(new FurionSandboxPluginManifestDocument(fileName, culture, content));
                }
            }
        }

        return new FurionSandboxPluginManifest(record.PluginId, documents);
    }

    /// <summary>
    /// 读取单个清单文件
    /// </summary>
    /// <param name="root">插件安装目录</param>
    /// <param name="fileName">文件名</param>
    /// <returns>文件文本，缺失、超限或不可读时为空</returns>
    private static string? ReadManifestFile(string root, string fileName)
    {
        var path = Path.Combine(root, fileName);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxManifestFileBytes)
            {
                return null;
            }

            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
