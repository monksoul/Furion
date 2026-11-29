// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查动态服务注册表是否还持有被卸载插件
/// </summary>
/// <remarks>
/// 只读检查，不修改任何登记。
/// </remarks>
/// <param name="services">动态服务注册表</param>
internal sealed class FurionDynamicServiceResidueProbe(FurionDynamicServiceRegistry services) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.DynamicServices;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        var count = services.CountPlugin(pluginId, FurionPluginResidueAttribution.BelongsTo(unloadedContext));
        return count > 0
            ? new FurionPluginResidueLeak(Source, "Dynamically registered services remain. Register them through the plugin container so they are torn down on unload.", count)
            : null;
    }
}
