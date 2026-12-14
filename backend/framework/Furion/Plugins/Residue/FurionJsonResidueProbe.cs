// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查 JSON 序列化选项是否还缓存插件类型元数据
/// </summary>
/// <remarks>
/// 只读扫描，不清空条目。
/// </remarks>
internal sealed class FurionJsonResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，250 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(250);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.Json;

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

        var scan = FurionJsonCacheAnchor.FindContextReferences(loadContext, s_scanBudget);
        if (scan.References.Count == 0)
        {
            if (scan.Truncated)
            {
                return FurionPluginResidueProbeOutcome.Incomplete(
                    "The JSON metadata cache scan reached its time budget before all options were inspected");
            }

            return FurionPluginResidueProbeOutcome.Clean;
        }

        var retainedCount = scan.References.Sum(static reference => reference.Count);
        var details = new List<string>();
        foreach (var reference in scan.References.Take(5))
        {
            details.Add($"{reference.Options} {reference.Area} {reference.Target} ({reference.Count})");
        }

        if (scan.References.Count > 5)
        {
            details.Add($"{scan.References.Count - 5} more entr(y/ies)");
        }

        if (scan.Truncated)
        {
            details.Add("scan truncated at its time budget");
        }

        return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
            Source,
            "JSON serializer options still cache metadata of the unloaded load context. Clear those entries before deactivation, or avoid serializing plugin types with process-wide serializer options.",
            retainedCount,
            string.Join("; ", details)));
    }
}
