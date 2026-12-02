// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Documentation;
using Furion.Plugins.Registry;
using System.Xml.XPath;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时宿主的状态查询与文档快照
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 宿主应用文档合并名
    /// </summary>
    private const string ApplicationDocumentName = "furion-application";

    /// <inheritdoc />
    public Assembly? GetAssembly(string pluginId) =>
        _runtimes.TryGetValue(pluginId, out var runtime) ? runtime.Assembly : null;

    /// <inheritdoc />
    public IReadOnlyList<FurionActivePluginSnapshot> GetAssemblies() =>
    [
        .. _runtimes.Select(static pair =>
            new FurionActivePluginSnapshot(pair.Key, pair.Value.Manifest.Version, pair.Value.Assembly.GetName().Name ?? string.Empty))
    ];

    /// <summary>
    /// 创建宿主与已启用插件的合并文档快照
    /// </summary>
    /// <returns>包含调用时全部成员的文档快照</returns>
    internal XPathDocument CreateApplicationDocumentSnapshot()
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { AppContext.BaseDirectory };
        CollectRuntimeDirectories(directories);
        return FurionPluginDocumentMerger.Build(ApplicationDocumentName, directories);
    }

    /// <summary>
    /// 创建指定插件的合并 XML 文档
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>
    /// 包含插件全部成员的文档
    /// 插件未运行时为空文档
    /// </returns>
    internal XPathDocument CreatePluginDocumentSnapshot(string pluginId)
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_runtimes.TryGetValue(pluginId, out var runtime))
        {
            var location = TryGetLocation(runtime.Assembly);
            var directory = string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
            if (!string.IsNullOrEmpty(directory))
            {
                directories.Add(directory);
            }
        }

        return FurionPluginDocumentMerger.Build(pluginId, directories);
    }
}
