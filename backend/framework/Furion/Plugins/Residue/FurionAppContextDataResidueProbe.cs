// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查进程级应用数据槽是否还持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不清空槽位。
/// </remarks>
internal sealed class FurionAppContextDataResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.AppContextData;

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

        var storeField = typeof(AppContext).GetField("s_dataStore", FurionCacheReflection.StaticMembers);
        if (storeField?.GetValue(null) is not IDictionary store)
        {
            return FurionPluginResidueProbeOutcome.Incomplete($"{FurionCacheAnchorTargets.AppContext}.s_dataStore could not be enumerated");
        }

        var retainedCount = 0;
        var details = new List<string>();
        string? scanError = null;
        try
        {
            lock (store)
            {
                foreach (DictionaryEntry entry in store)
                {
                    if (entry.Key is not string name || !FurionCacheReflection.ReferencesContextGraph(entry.Value, loadContext, 2, out _))
                    {
                        continue;
                    }

                    retainedCount++;
                    if (details.Count < 5)
                    {
                        details.Add(name);
                    }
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
                "The process-wide application data store still holds values of the unloaded load context. Stop storing plugin objects with AppContext.SetData or AppDomain.SetData, or let the app-context-data cache anchor clear those slots on unload.",
                retainedCount,
                string.Join("; ", details)));
        }

        return scanError is not null
            ? FurionPluginResidueProbeOutcome.Incomplete($"The application data store scan failed with {scanError}")
            : FurionPluginResidueProbeOutcome.Clean;
    }
}
