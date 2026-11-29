// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查插件装载宿主是否还持有被卸载插件
/// </summary>
/// <remarks>
/// 只读检查，不修改任何登记。
/// </remarks>
/// <param name="host">插件装载宿主</param>
internal sealed class FurionRuntimeResidueProbe(IFurionPluginHost host) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.Runtime;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        var assembly = host.GetAssembly(pluginId);
        if (assembly is null)
        {
            return null;
        }

        var belongsTo = FurionPluginResidueAttribution.BelongsTo(unloadedContext);
        return belongsTo is null || belongsTo(assembly)
            ? new FurionPluginResidueLeak(Source, "The runtime entry is still registered. Drop it before unloading so the load context can be collected and the plugin files deleted.")
            : null;
    }
}
