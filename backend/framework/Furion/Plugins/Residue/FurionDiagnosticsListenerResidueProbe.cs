// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查运行时诊断监听器表是否还持有插件回调
/// </summary>
/// <remarks>
/// 只读扫描，不移除监听器。
/// </remarks>
internal sealed class FurionDiagnosticsListenerResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 承载监听器列表的宿主类型全名
    /// </summary>
    private static readonly string[] s_listenerHostTypeNames =
    [
        "System.Diagnostics.ActivitySource",
        "System.Diagnostics.Metrics.MeterListener"
    ];

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.DiagnosticsListeners;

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
        var incomplete = new List<string>();
        try
        {
            foreach (var typeName in s_listenerHostTypeNames)
            {
                var hostType = FurionCacheReflection.FindTypeByName(typeName);
                if (hostType is null)
                {
                    incomplete.Add($"The diagnostics listener host type {typeName} could not be resolved");
                    continue;
                }

                foreach (var field in hostType.GetFields(FurionCacheReflection.StaticMembers))
                {
                    retainedCount += CountOwnedListeners(field.GetValue(null), loadContext, $"{hostType.Name}.{field.Name}", details);
                }
            }

            retainedCount += CountActiveSourceListeners(loadContext, details, incomplete);
            retainedCount += CountInstrumentListenerSubscriptions(loadContext, details, incomplete);
            retainedCount += CountDiagnosticListenerSubscriptions(loadContext, details, incomplete);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            incomplete.Add($"The diagnostics listener scan failed with {exception.GetType().Name}");
        }

        if (retainedCount > 0)
        {
            if (incomplete.Count > 0)
            {
                details.Add("scan incomplete: " + string.Join("; ", incomplete.Take(2)));
            }

            return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                Source,
                "Runtime diagnostics listener tables still reference callbacks of the unloaded load context. Dispose every listener and activity source before deactivation.",
                retainedCount,
                string.Join("; ", details.Take(5))));
        }

        return incomplete.Count > 0
            ? FurionPluginResidueProbeOutcome.Incomplete(string.Join("; ", incomplete.Take(5)))
            : FurionPluginResidueProbeOutcome.Clean;
    }

    /// <summary>
    /// 统计活动源实例列表里归属插件的监听器
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="details">命中位置明细</param>
    /// <param name="incomplete">无法检查的位置说明</param>
    /// <returns>监听器数量</returns>
    private static int CountActiveSourceListeners(AssemblyLoadContext loadContext, List<string> details, List<string> incomplete)
    {
        var sourceType = FurionCacheReflection.FindTypeByName("System.Diagnostics.ActivitySource");
        var activeSourcesField = sourceType?.GetField("s_activeSources", FurionCacheReflection.StaticMembers);
        if (activeSourcesField is null)
        {
            incomplete.Add("The ActivitySource.s_activeSources field could not be resolved");
            return 0;
        }

        var activeSources = activeSourcesField.GetValue(null);
        if (activeSources is null)
        {
            return 0;
        }

        if (FurionDiagnosticsListenerCacheAnchor.AsEnumerable(activeSources) is not { } sources)
        {
            incomplete.Add($"The active source collection {activeSources.GetType().FullName} has an unsupported shape");
            return 0;
        }

        var count = 0;
        foreach (var source in sources)
        {
            if (source is null)
            {
                continue;
            }

            foreach (var field in source.GetType().GetFields(FurionCacheReflection.InstanceMembers))
            {
                if (!field.FieldType.IsGenericType
                    || field.FieldType.GetGenericArguments()[0] != typeof(ActivityListener))
                {
                    continue;
                }

                count += CountOwnedListeners(field.GetValue(source), loadContext,
                    $"{source.GetType().Name}.{field.Name}", details);
            }
        }

        return count;
    }

    /// <summary>
    /// 统计一个集合里归属插件的监听器
    /// </summary>
    /// <param name="value">集合字段值</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="area">命中位置</param>
    /// <param name="details">命中位置明细</param>
    /// <returns>监听器数量</returns>
    private static int CountOwnedListeners(object? value, AssemblyLoadContext loadContext, string area, List<string> details)
    {
        if (value is null || FurionDiagnosticsListenerCacheAnchor.AsEnumerable(value) is not { } items)
        {
            return 0;
        }

        var count = 0;
        foreach (var item in items)
        {
            if (item is not null && FurionDiagnosticsListenerCacheAnchor.ListenerReferencesContext(item, loadContext))
            {
                count++;
            }
        }

        if (count > 0)
        {
            details.Add($"{area} ({count})");
        }

        return count;
    }

    /// <summary>
    /// 统计计量仪器订阅表里仍持有插件监听器的条目
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="details">命中位置明细</param>
    /// <param name="incomplete">无法检查的位置说明</param>
    /// <returns>订阅条目数</returns>
    private static int CountInstrumentListenerSubscriptions(AssemblyLoadContext loadContext, List<string> details, List<string> incomplete)
    {
        var meterType = FurionCacheReflection.FindTypeByName(FurionCacheAnchorTargets.Metrics);
        var metersField = meterType?.GetField("s_allMeters", FurionCacheReflection.StaticMembers);
        if (metersField?.GetValue(null) is not IEnumerable meters)
        {
            incomplete.Add($"{FurionCacheAnchorTargets.Metrics}.s_allMeters could not be enumerated");
            return 0;
        }

        var count = 0;
        foreach (var meter in meters.Cast<object?>().ToArray())
        {
            if (meter is null)
            {
                continue;
            }

            var instrumentsField = FurionCacheReflection.FindInstanceFieldInHierarchy(meter.GetType(), "_instruments");
            if (instrumentsField is null)
            {
                incomplete.Add("Meter._instruments could not be resolved");
                continue;
            }

            if (instrumentsField.GetValue(meter) is not IEnumerable instruments)
            {
                continue;
            }

            foreach (var instrument in instruments.Cast<object?>().ToArray())
            {
                if (instrument is null)
                {
                    continue;
                }

                var subscriptionsField = FurionCacheReflection.FindInstanceFieldInHierarchy(instrument.GetType(), "_subscriptions");
                if (subscriptionsField is null)
                {
                    incomplete.Add("Instrument._subscriptions could not be resolved");
                    continue;
                }

                var subscriptions = subscriptionsField.GetValue(instrument);
                if (subscriptions is null)
                {
                    continue;
                }

                if (FurionDiagnosticsListenerCacheAnchor.AsEnumerable(subscriptions) is not { } subscriptionItems)
                {
                    incomplete.Add($"Instrument._subscriptions has an unsupported shape {subscriptions.GetType().FullName}");
                    continue;
                }

                foreach (var subscription in subscriptionItems.Cast<object?>().ToArray())
                {
                    var listener = subscription?.GetType().GetProperty("Listener", FurionCacheReflection.InstanceMembers)?.GetValue(subscription);
                    if (listener is not null
                        && FurionDiagnosticsListenerCacheAnchor.ListenerReferencesContext(listener, loadContext))
                    {
                        count++;
                    }
                }
            }
        }

        if (count > 0)
        {
            details.Add($"Instrument._subscriptions ({count})");
        }

        return count;
    }

    /// <summary>
    /// 统计诊断监听器的插件订阅
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="details">命中位置明细</param>
    /// <param name="incomplete">无法检查的位置说明</param>
    /// <returns>订阅或插件创建监听器的数量</returns>
    private static int CountDiagnosticListenerSubscriptions(AssemblyLoadContext loadContext, List<string> details, List<string> incomplete)
    {
        var listenerType = FurionCacheReflection.FindTypeByName("System.Diagnostics.DiagnosticListener");
        if (listenerType is null)
        {
            incomplete.Add("System.Diagnostics.DiagnosticListener could not be resolved");
            return 0;
        }

        var lockObject = listenerType.GetField("s_allListenersLock", FurionCacheReflection.StaticMembers)?.GetValue(null);
        if (lockObject is null)
        {
            incomplete.Add("DiagnosticListener.s_allListenersLock could not be resolved");
            return 0;
        }

        var allListenerCount = 0;
        var subscriptionCount = 0;
        var ownedListenerCount = 0;
        var incompleteReported = false;
        Monitor.Enter(lockObject);
        try
        {
            var all = listenerType.GetField("s_allListenerObservable", FurionCacheReflection.StaticMembers)?.GetValue(null);
            if (all?.GetType().GetField("_subscriptions", FurionCacheReflection.InstanceMembers)?.GetValue(all) is { } allNode)
            {
                while (allNode is not null)
                {
                    var subscriber = allNode.GetType().GetField("Subscriber", FurionCacheReflection.InstanceMembers)?.GetValue(allNode);
                    if (FurionCacheReflection.ReferencesContextGraph(subscriber, loadContext, 3, out var graphIncomplete))
                    {
                        allListenerCount++;
                    }
                    else if (graphIncomplete && !incompleteReported)
                    {
                        incompleteReported = true;
                        incomplete.Add("A DiagnosticListener.AllListeners subscriber could not be inspected safely");
                    }

                    allNode = allNode.GetType().GetField("Next", FurionCacheReflection.InstanceMembers)?.GetValue(allNode);
                }
            }

            var listener = listenerType.GetField("s_allListeners", FurionCacheReflection.StaticMembers)?.GetValue(null);
            while (listener is not null)
            {
                var runtimeType = listener.GetType();
                if (FurionCacheReflection.OwnedByContext(runtimeType, loadContext))
                {
                    ownedListenerCount++;
                }

                if (runtimeType.GetField("_subscriptions", FurionCacheReflection.InstanceMembers)?.GetValue(listener) is { } node)
                {
                    while (node is not null)
                    {
                        if (FurionDiagnosticsListenerCacheAnchor.DiagnosticSubscriptionReferencesContext(node, loadContext, out var nodeIncomplete))
                        {
                            subscriptionCount++;
                        }
                        else if (nodeIncomplete && !incompleteReported)
                        {
                            incompleteReported = true;
                            incomplete.Add("A DiagnosticListener subscription could not be inspected safely");
                        }

                        node = node.GetType().GetField("Next", FurionCacheReflection.InstanceMembers)?.GetValue(node);
                    }
                }

                listener = runtimeType.GetField("_next", FurionCacheReflection.InstanceMembers)?.GetValue(listener);
            }
        }
        finally
        {
            Monitor.Exit(lockObject);
        }

        if (allListenerCount > 0)
        {
            details.Add($"DiagnosticListener.AllListeners ({allListenerCount})");
        }

        if (subscriptionCount > 0)
        {
            details.Add($"DiagnosticListener._subscriptions ({subscriptionCount})");
        }

        if (ownedListenerCount > 0)
        {
            details.Add($"DiagnosticListener.s_allListeners ({ownedListenerCount})");
        }

        return allListenerCount + subscriptionCount + ownedListenerCount;
    }
}
