// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查插件是否由自身请求发起停用
/// </summary>
/// <remarks>
/// 只读读取登记表，不改写任何状态。
/// 命中时说明旧装载上下文被发起请求的栈帧钉住。
/// </remarks>
internal sealed class FurionSelfInitiatedRetirementResidueProbe : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.SelfInitiatedRetirement;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out _))
        {
            return null;
        }

        return FurionSelfInitiatedRetirementRegistry.Contains(pluginId, unloadedContext)
            ? new FurionPluginResidueLeak(
                Source,
                "This plugin was reloaded or upgraded by a request served by the plugin itself, so the request that started the operation keeps the previous load context alive until it finishes. The other probes stay clean because nothing else holds the plugin; restart the host to finish the cleanup, or trigger the operation from outside this plugin's own endpoints.")
            : null;
    }
}
