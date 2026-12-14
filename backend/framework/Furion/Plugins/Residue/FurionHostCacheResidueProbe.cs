// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查宿主单例实例缓存是否还持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不改写缓存。
/// </remarks>
/// <param name="services">宿主服务提供器</param>
internal sealed class FurionHostCacheResidueProbe(IServiceProvider services) : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，750 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(750);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.HostCaches;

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

        var scan = FurionHostCacheEviction.FindContextReferences(services, loadContext, s_scanBudget);
        var graph = scan.Retained == 0
            ? FurionHostCacheEviction.FindGraphReferences(services, loadContext, s_scanBudget)
            : new FurionHostCacheEviction.HostCacheScanResult(0, 0, [], 0, 0, false, 0);
        var retained = scan.Retained + graph.Retained;
        if (retained == 0)
        {
            if (scan.Truncated || graph.Truncated || scan.Unverified > 0 || graph.Unverified > 0)
            {
                return FurionPluginResidueProbeOutcome.Incomplete(
                    $"The host-cache scan was incomplete: truncated={scan.Truncated || graph.Truncated}, unverified={scan.Unverified + graph.Unverified}");
            }

            return FurionPluginResidueProbeOutcome.Clean;
        }

        var details = new List<string>();
        foreach (var holder in scan.Holders.Concat(graph.Holders).Take(5))
        {
            details.Add($"{holder.Field} ({holder.Count})");
        }

        if (scan.Holders.Count + graph.Holders.Count > 5)
        {
            details.Add($"{scan.Holders.Count + graph.Holders.Count - 5} more field(s)");
        }

        if (scan.Truncated || graph.Truncated)
        {
            details.Add("scan truncated at its traversal bound");
        }

        if (scan.Unverified > 0)
        {
            details.Add($"{scan.Unverified} dictionary or dictionaries could not be inspected safely");
        }

        if (graph.Unverified > 0)
        {
            details.Add($"{graph.Unverified} object graph field(s) could not be inspected safely");
        }

        return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
            Source,
            "A host singleton instance cache still references the unloaded load context. Stop caching plugin types in your own dictionaries, and clear the host-side cache before the load context can be collected.",
            retained,
            string.Join("; ", details)));
    }
}
