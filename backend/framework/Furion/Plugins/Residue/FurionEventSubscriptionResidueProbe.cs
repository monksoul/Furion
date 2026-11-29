// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查事件总线是否还持有被卸载插件
/// </summary>
/// <remarks>
/// 只读检查，不修改任何登记。
/// </remarks>
/// <param name="eventBus">事件总线</param>
internal sealed class FurionEventSubscriptionResidueProbe(FurionEventBus eventBus) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.EventSubscriptions;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        var count = eventBus.CountPluginSubscriptions(pluginId, FurionPluginResidueAttribution.BelongsTo(unloadedContext));
        return count > 0
            ? new FurionPluginResidueLeak(Source, "Event handlers are still subscribed. Publish handlers through the plugin so the runtime removes them on unload.", count)
            : null;
    }
}
