// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查数组池是否还持有插件元素类型的缓冲数组
/// </summary>
/// <remarks>
/// 只读扫描，不清空缓冲数组。
/// </remarks>
internal sealed class FurionArrayPoolResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，250 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(250);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.ArrayPools;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
        => InspectOutcome(pluginId, unloadedContext).Leak;

    /// <inheritdoc />
    public FurionPluginResidueProbeOutcome InspectOutcome(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var loadContext))
        {
            return FurionPluginResidueProbeOutcome.Clean;
        }

        var scan = FurionArrayPoolCacheAnchor.FindContextReferences(loadContext, s_scanBudget);
        if (scan.References.Count == 0)
        {
            if (scan.Truncated)
            {
                return FurionPluginResidueProbeOutcome.Incomplete(
                    "The array-pool scan reached its time budget before all plugin types were inspected");
            }

            return FurionPluginResidueProbeOutcome.Clean;
        }

        var retainedCount = scan.References.Sum(static reference => reference.Count);
        var details = new List<string>();
        foreach (var reference in scan.References.Take(5))
        {
            details.Add($"{reference.ElementType} ({reference.Count})");
        }

        if (scan.References.Count > 5)
        {
            details.Add($"{scan.References.Count - 5} more element type(s)");
        }

        if (scan.Truncated)
        {
            details.Add("scan truncated at its time budget");
        }

        return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
            Source,
            "Array pools still hold rented buffers of the unloaded load context. Return every rented buffer before deactivation, or stop renting from ArrayPool<T> for plugin element types.",
            retainedCount,
            string.Join("; ", details)));
    }
}
