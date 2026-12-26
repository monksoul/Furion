// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查进程级跟踪监听器集合是否还持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不摘除监听器。
/// </remarks>
internal sealed class FurionTraceListenerResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.TraceListeners;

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

        var retainedCount = 0;
        var details = new List<string>();
        string? scanError = null;
        try
        {
            foreach (var listener in Trace.Listeners.Cast<TraceListener>().ToArray())
            {
                if (!FurionCacheReflection.OwnedByContext(listener.GetType(), loadContext))
                {
                    continue;
                }

                retainedCount++;
                if (details.Count < 5)
                {
                    details.Add(listener.GetType().FullName ?? listener.GetType().Name);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            scanError = exception.GetType().Name;
            details.Add($"scan failed with {scanError}");
        }

        if (retainedCount > 0)
        {
            return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                Source,
                "The process-wide trace listener collection still holds listeners of the unloaded load context. Remove them from Trace.Listeners before deactivation, or let the trace-listeners cache anchor remove them on unload.",
                retainedCount,
                string.Join("; ", details)));
        }

        return scanError is not null
            ? FurionPluginResidueProbeOutcome.Incomplete($"The trace listener scan failed with {scanError}")
            : FurionPluginResidueProbeOutcome.Clean;
    }
}
