// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查宿主内存缓存中的插件键与插件值
/// </summary>
/// <remarks>
/// 只读扫描，不删除条目。
/// 扫描失败时返回未知结局，不抛异常。
/// </remarks>
/// <param name="services">宿主服务提供器</param>
internal sealed class FurionMemoryCacheResidueProbe(IServiceProvider services) : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 单次扫描时间上限，500 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(500);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.MemoryCache;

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

        var scan = FurionMemoryCacheEviction.Scan(
            services,
            loadContext,
            s_scanBudget,
            mutate: false);
        if (scan.Failures > 0)
        {
            return FurionPluginResidueProbeOutcome.Incomplete(
                $"The memory-cache probe could not inspect {scan.Failures} host memory cache operation(s)");
        }

        if (scan.Retained == 0)
        {
            if (scan.Truncated)
            {
                return FurionPluginResidueProbeOutcome.Incomplete(
                    "The memory-cache scan reached its time budget before all entries were inspected");
            }

            return FurionPluginResidueProbeOutcome.Clean;
        }

        var details = new List<string>();
        foreach (var reference in scan.References.Take(5))
        {
            details.Add(
                $"{reference.Cache} [{reference.Key} -> {reference.Value}; keyOwned={reference.KeyOwned}, valueOwned={reference.ValueOwned}]");
        }

        if (scan.References.Count > 5)
        {
            details.Add($"{scan.References.Count - 5} more cache entry or entries");
        }

        if (scan.Truncated)
        {
            details.Add("scan truncated at its time budget");
        }

        return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
            Source,
            "The host memory cache still holds plugin-owned keys or values. Remove plugin entries when the plugin stops, or let the memory-cache anchor evict them before unload.",
            scan.Retained,
            string.Join("; ", details)));
    }
}
