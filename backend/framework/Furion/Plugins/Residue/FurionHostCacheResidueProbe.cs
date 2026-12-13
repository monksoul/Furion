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
internal sealed class FurionHostCacheResidueProbe(IServiceProvider services) : IFurionPluginResidueProbe
{
    /// <summary>
    /// 单次扫描时间上限，750 毫秒
    /// </summary>
    private static readonly TimeSpan s_scanBudget = TimeSpan.FromMilliseconds(750);

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.HostCaches;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var loadContext))
        {
            return null;
        }

        var scan = FurionHostCacheEviction.FindContextReferences(services, loadContext, s_scanBudget);
        if (scan.Retained == 0)
        {
            return null;
        }

        var details = new List<string>();
        foreach (var holder in scan.Holders.Take(5))
        {
            details.Add($"{holder.Field} ({holder.Count})");
        }

        if (scan.Holders.Count > 5)
        {
            details.Add($"{scan.Holders.Count - 5} more field(s)");
        }

        if (scan.Truncated)
        {
            details.Add("scan truncated at its traversal bound");
        }

        return new FurionPluginResidueLeak(
            Source,
            "A host singleton instance cache still references the unloaded load context. Stop caching plugin types in your own dictionaries, and clear the host-side cache before the load context can be collected.",
            scan.Retained,
            string.Join("; ", details));
    }
}
