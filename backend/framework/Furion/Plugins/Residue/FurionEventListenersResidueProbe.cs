// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;
using System.Diagnostics.Tracing;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查运行时事件监听器静态表是否还持有插件
/// </summary>
/// <remarks>
/// 只读扫描，不释放监听器与事件源。
/// </remarks>
internal sealed class FurionEventListenersResidueProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <summary>
    /// 监听器静态表宿主类型全名
    /// </summary>
    private const string EventListenerTypeName = "System.Diagnostics.Tracing.EventListener";

    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.EventListeners;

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

        var hostType = FurionCacheReflection.FindTypeByName(EventListenerTypeName);
        if (hostType is null)
        {
            return FurionPluginResidueProbeOutcome.Incomplete($"The event listener host type {EventListenerTypeName} could not be resolved");
        }

        var details = new List<string>();
        try
        {
            var listenerCount = CountOwnedListeners(hostType, loadContext, out var listenerIncomplete);
            var sourceCount = CountOwnedEventSources(hostType, loadContext, out var sourceIncomplete);
            var retained = listenerCount + sourceCount;
            if (retained > 0)
            {
                if (listenerCount > 0)
                {
                    details.Add($"EventListener.s_Listeners ({listenerCount})");
                }

                if (sourceCount > 0)
                {
                    details.Add($"EventListener.s_EventSources ({sourceCount})");
                }

                if (listenerIncomplete || sourceIncomplete)
                {
                    details.Add("scan incomplete: listener table shape was not fully inspected");
                }

                return FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                    Source,
                    "Runtime event listener tables still reference the unloaded load context. Dispose plugin listeners and event sources before deactivation.",
                    retained,
                    string.Join("; ", details)));
            }

            return listenerIncomplete || sourceIncomplete
                ? FurionPluginResidueProbeOutcome.Incomplete("The event listener table shape could not be fully inspected")
                : FurionPluginResidueProbeOutcome.Clean;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return FurionPluginResidueProbeOutcome.Incomplete($"The event listener scan failed with {exception.GetType().Name}");
        }
    }

    /// <summary>
    /// 统计监听器链表里归属插件的监听器
    /// </summary>
    /// <param name="hostType">监听器静态表宿主类型</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="incomplete">表结构不完整时为真</param>
    /// <returns>监听器数量</returns>
    private static int CountOwnedListeners(Type hostType, AssemblyLoadContext loadContext, out bool incomplete)
    {
        incomplete = false;
        var listenersField = hostType.GetField("s_Listeners", FurionCacheReflection.StaticMembers);
        if (listenersField is null)
        {
            incomplete = true;
            return 0;
        }

        var head = listenersField.GetValue(null);
        if (head is null)
        {
            return 0;
        }

        var nextField = FindNextField(listenersField.FieldType);
        if (nextField is null)
        {
            incomplete = true;
            return 0;
        }

        var count = 0;
        var current = head;
        var inspected = 0;
        while (current is not null)
        {
            if (++inspected > 10000)
            {
                incomplete = true;
                break;
            }

            if (FurionCacheReflection.OwnedByContext(current.GetType(), loadContext))
            {
                count++;
            }

            current = nextField.GetValue(current);
        }

        return count;
    }

    /// <summary>
    /// 统计事件源列表里归属插件的事件源
    /// </summary>
    /// <param name="hostType">监听器静态表宿主类型</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="incomplete">表结构不完整时为真</param>
    /// <returns>事件源数量</returns>
    private static int CountOwnedEventSources(Type hostType, AssemblyLoadContext loadContext, out bool incomplete)
    {
        incomplete = false;
        var sourcesField = hostType.GetField("s_EventSources", FurionCacheReflection.StaticMembers);
        if (sourcesField?.GetValue(null) is not IEnumerable entries || entries is string)
        {
            incomplete = true;
            return 0;
        }

        var count = 0;
        foreach (var entry in entries)
        {
            var source = entry switch
            {
                EventSource direct => direct,
                WeakReference<EventSource> weak when weak.TryGetTarget(out var target) => target,
                WeakReference { Target: EventSource weakTarget } => weakTarget,
                _ => null
            };

            if (source is not null && FurionCacheReflection.OwnedByContext(source.GetType(), loadContext))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 沿监听器继承链查找链表后继字段
    /// </summary>
    /// <param name="listenerType">监听器类型</param>
    /// <returns>后继字段，未找到时为空</returns>
    private static FieldInfo? FindNextField(Type listenerType)
    {
        for (var type = listenerType; type is not null && type != typeof(object); type = type.BaseType)
        {
            if (type.GetField("m_Next", FurionCacheReflection.InstanceMembers) is { } field)
            {
                return field;
            }
        }

        return null;
    }
}
