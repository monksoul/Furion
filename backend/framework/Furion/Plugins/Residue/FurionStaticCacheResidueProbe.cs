// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查静态类型缓存是否还持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不改写缓存。
/// </remarks>
internal sealed class FurionStaticCacheResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，1500 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(1500);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.StaticCaches;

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

        var scan = FurionMvcCacheAnchor.FindContextReferences(loadContext, s_scanBudget, FurionMvcCacheAnchor.HasCompiledViews(loadContext));
        if (scan.References.Count == 0)
        {
            if (scan.Truncated || scan.Unverified > 0 || scan.IncompleteReason is not null)
            {
                return FurionPluginResidueProbeOutcome.Incomplete(
                    $"The static-cache scan was incomplete: truncated={scan.Truncated}, unverified={scan.Unverified}, candidateGap={scan.IncompleteReason ?? "none"}");
            }

            return FurionPluginResidueProbeOutcome.Clean;
        }

        var retainedCount = scan.References.Sum(static reference => reference.Count);
        var details = new List<string>();
        foreach (var reference in scan.References.Take(5))
        {
            details.Add($"{reference.Field} ({reference.Count})");
        }

        if (scan.References.Count > 5)
        {
            details.Add($"{scan.References.Count - 5} more field(s)");
        }

        if (scan.Unverified > 0)
        {
            details.Add($"{scan.Unverified} dictionary or dictionaries could not be inspected safely");
        }

        if (scan.Truncated)
        {
            details.Add("scan truncated at its time budget");
        }

        if (scan.IncompleteReason is { } incompleteReason)
        {
            details.Add("candidate gap: " + incompleteReason);
        }

        return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
            Source,
            "Process-wide static caches still reference the unloaded load context. Stop caching plugin types in static dictionaries, or clear those entries before unloading.",
            retainedCount,
            string.Join("; ", details)));
    }
}
