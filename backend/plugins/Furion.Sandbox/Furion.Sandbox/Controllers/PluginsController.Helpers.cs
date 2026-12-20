// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Sandbox.Models;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的读取辅助成员
/// </summary>
public sealed partial class PluginsController
{
    /// <summary>
    /// 读取插件根目录的说明文档
    /// </summary>
    /// <remarks>
    /// 识别 <c>README</c>、<c>LICENSE</c>、<c>CHANGELOG</c>，<c>README</c> 也接受 <c>readme.txt</c>。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <returns>文档，目录不存在或全部缺失时为空</returns>
    private static FurionSandboxPluginDocuments? ReadRootDocuments(string? installPath)
    {
        if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath))
        {
            return null;
        }

        var readme = ReadDocument(installPath, "README.md") ?? ReadDocument(installPath, "readme.txt");
        var license = ReadDocument(installPath, "LICENSE") ?? ReadDocument(installPath, "LICENSE.md");
        var changelog = ReadDocument(installPath, "CHANGELOG.md");
        return readme is null && license is null && changelog is null
            ? null
            : new FurionSandboxPluginDocuments(readme, license, changelog);
    }

    /// <summary>
    /// 读取单个根文档，超过 256 KB 为空
    /// </summary>
    /// <param name="root">插件根目录</param>
    /// <param name="name">文件名</param>
    /// <returns>文档文本，缺失、超限或不可读时为空</returns>
    private static string? ReadDocument(string root, string name)
    {
        const int maxDocumentBytes = 256 * 1024;
        var path = Path.Combine(root, name);
        if (!File.Exists(path) || new FileInfo(path).Length > maxDocumentBytes)
        {
            return null;
        }

        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// 取插件形状的稳定标识
    /// </summary>
    /// <param name="shape">插件形状</param>
    /// <returns>形状标识</returns>
    private static string ShapeText(FurionPluginShape shape) => shape switch
    {
        FurionPluginShape.Process => "process",
        FurionPluginShape.Frontend => "frontend",
        _ => "inProcess"
    };

    /// <summary>
    /// 取运行状态的小写标识
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>状态小写标识</returns>
    private static string StateText(FurionPluginRecord record) => record.State.ToString().ToLowerInvariant();

    /// <summary>
    /// 取残留探针结果的稳定标识
    /// </summary>
    /// <param name="status">探针结果</param>
    /// <returns>探针结果标识</returns>
    private static string ResidueProbeStatusText(FurionPluginResidueProbeStatus status) => status switch
    {
        FurionPluginResidueProbeStatus.Clean => "clean",
        FurionPluginResidueProbeStatus.Leak => "leak",
        FurionPluginResidueProbeStatus.Failed => "failed",
        _ => "unknown"
    };

    /// <summary>
    /// 取残留状态的稳定标识
    /// </summary>
    /// <param name="status">残留状态</param>
    /// <returns>残留状态标识</returns>
    private static string ResidueStatusText(FurionPluginResidueStatus status) => status switch
    {
        FurionPluginResidueStatus.Clean => "clean",
        FurionPluginResidueStatus.RestartPending => "restart-pending",
        FurionPluginResidueStatus.LeakSuspected => "leak-suspected",
        FurionPluginResidueStatus.NoLoadContext => "no-load-context",
        _ => "unknown"
    };

    /// <summary>
    /// 把插件记录映射为列表行
    /// </summary>
    /// <remarks>
    /// 只有已启用的插件返回公开地址与图标地址，未启用、禁用或失败时这两项为空。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="manifest">本地化后的清单</param>
    /// <param name="installed">是否来自安装账本</param>
    /// <returns>列表行</returns>
    private FurionSandboxPluginRow ToRow(FurionPluginRecord record, FurionPluginManifest manifest, bool installed)
    {
        var enabled = record.State == FurionPluginState.Enabled;
        string? publicPath = null;
        if (enabled)
        {
            try
            {
                publicPath = administration.GetPublicPrefix(record.PluginId);
            }
            catch (FurionPluginNotFoundException)
            {
            }
        }

        return new(
            record.PluginId,
            manifest.Name,
            manifest.Version,
            StateText(record),
            installed ? "installed" : "developer",
            manifest.MountAt.ToString().ToLowerInvariant(),
            ShapeText(manifest.Shape),
            manifest.IsSystem,
            enabled ? BuildIconUrl(record.PluginId, manifest) : null,
            publicPath,
            record.InstalledAtUtc)
        {
            Dependents = administration.FindDependents(record.PluginId),
            Tags = manifest.Tags
        };
    }
}
