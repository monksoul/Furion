// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;
using System.Diagnostics.Tracing;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理运行时事件监听器静态表
/// </summary>
/// <remarks>
/// 取不到运行时私有锁对象时登记失败并写警告日志，不改写静态表，也不释放目标。
/// 监听器类型、事件源静态表或链表字段取不到时登记为失败。
/// </remarks>
internal sealed class FurionEventListenerCacheAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 运行时事件监听器静态表宿主类型全名
    /// </summary>
    private const string EventListenerTypeName = "System.Diagnostics.Tracing.EventListener";

    /// <summary>
    /// 监听器链表头字段名
    /// </summary>
    private const string ListenersFieldName = "s_Listeners";

    /// <summary>
    /// 监听器链表后继字段名
    /// </summary>
    private const string NextFieldName = "m_Next";

    /// <summary>
    /// 事件源列表字段名
    /// </summary>
    private const string EventSourcesFieldName = "s_EventSources";

    /// <summary>
    /// 事件源静态表的目标名
    /// </summary>
    private const string EventSourceListTargetName = "System.Diagnostics.Tracing.EventListener.s_EventSources";

    /// <summary>
    /// 监听器静态表锁字段名
    /// </summary>
    private const string LockFieldName = "s_EventSourceCreatedLock";

    /// <summary>
    /// 监听器静态表锁属性名
    /// </summary>
    private const string LockPropertyName = "EventListenersLock";

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = ResolveLogger(context);
        var hostType = FindTypeByName(EventListenerTypeName);
        if (hostType is null)
        {
            ReportMissingTarget(context, logger, EventListenerTypeName);
            return;
        }

        var removed = EvictHost(hostType, context, logger);
        if (removed > 0)
        {
            logger?.LogDebug("Removed {Count} runtime event listener or event source of plugin {PluginId}.", removed,
                context.PluginId);
        }
    }

    /// <summary>
    /// 清理宿主类型上的运行时事件监听器静态表
    /// </summary>
    /// <param name="hostType">宿主类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <returns>移除数量</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    internal int EvictHost(Type hostType, FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(hostType);
        ArgumentNullException.ThrowIfNull(context);

        return EvictHost(hostType, context, ResolveLogger(context));
    }

    /// <summary>
    /// 清理宿主类型上的运行时事件监听器静态表
    /// </summary>
    /// <remarks>
    /// 取不到锁对象时登记失败并直接返回。
    /// </remarks>
    /// <param name="hostType">宿主类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>移除数量</returns>
    private static int EvictHost(Type hostType, FurionCacheEvictionContext context, ILogger? logger)
    {
        var syncObject = FindEventListenersLock(hostType);
        if (syncObject is null)
        {
            ReportFailure(context, logger,
                $"lock object of {hostType.FullName} runtime event listener tables is unavailable; no listener or event source was modified or disposed");
            return 0;
        }

        var removed = 0;
        var ownedListeners = new List<EventListener>();
        var ownedSources = new List<(object Entry, EventSource Source)>();
        try
        {
            Monitor.Enter(syncObject);
            try
            {
                CollectOwnedListeners(hostType, context, logger, ownedListeners);
                CollectOwnedEventSources(hostType, context, logger, ownedSources);
            }
            finally
            {
                Monitor.Exit(syncObject);
            }

            removed += DisposeListeners(ownedListeners, context, logger);
            removed += DisposeEventSources(ownedSources, context, logger);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ReportException(context, logger, $"clearing runtime event listener tables of {hostType.FullName}",
                exception);
        }

        return removed;
    }

    /// <summary>
    /// 解析运行时事件监听器静态表的锁对象
    /// </summary>
    /// <param name="hostType">宿主类型</param>
    /// <returns>锁对象，未找到返回空</returns>
    private static object? FindEventListenersLock(Type hostType)
    {
        var lockProperty = hostType.GetProperty(LockPropertyName, StaticMembers);
        if (lockProperty is not null && lockProperty.GetIndexParameters().Length == 0)
        {
            try
            {
                if (lockProperty.GetValue(null) is { } fromProperty)
                {
                    return fromProperty;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        var lockField = hostType.GetField(LockFieldName, StaticMembers);
        if (lockField is not null)
        {
            try
            {
                if (lockField.GetValue(null) is { } fromField)
                {
                    return fromField;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        var eventSourcesField = hostType.GetField(EventSourcesFieldName, StaticMembers);
        try
        {
            return eventSourcesField?.GetValue(null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 收集归属插件的监听器
    /// </summary>
    /// <param name="hostType">宿主类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="owned">收集到的监听器</param>
    private static void CollectOwnedListeners(Type hostType, FurionCacheEvictionContext context, ILogger? logger,
        List<EventListener> owned)
    {
        var listenersField = hostType.GetField(ListenersFieldName, StaticMembers);
        if (listenersField is null)
        {
            ReportMissingTarget(context, logger, $"{hostType.FullName}.{ListenersFieldName}");
            return;
        }

        var head = listenersField.GetValue(null);
        if (head is null)
        {
            return;
        }

        var nextField = FindNextField(listenersField.FieldType);
        if (nextField is null)
        {
            ReportMissingTarget(context, logger, $"{listenersField.FieldType.FullName}.{NextFieldName}");
            return;
        }

        var current = head;
        while (current is not null)
        {
            if (current is not EventListener listener)
            {
                ReportFailure(context, logger,
                    $"listener table {hostType.FullName}.{ListenersFieldName} contains {current.GetType().FullName}, which is not an EventListener; the remaining listeners were not inspected");
                return;
            }

            if (OwnedByContext(listener.GetType(), context.LoadContext) ||
                OwnedByAssembly(listener.GetType(), context.PluginAssembly))
            {
                owned.Add(listener);
            }

            current = nextField.GetValue(current);
        }
    }

    /// <summary>
    /// 沿监听器继承链查找链表后继字段
    /// </summary>
    /// <param name="listenerType">监听器类型</param>
    /// <returns>后继字段，未找到返回空</returns>
    private static FieldInfo? FindNextField(Type listenerType)
    {
        for (var type = listenerType; type is not null && type != typeof(object); type = type.BaseType)
        {
            if (type.GetField(NextFieldName, InstanceMembers) is { } field)
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>
    /// 在锁内摘除归属插件的事件源条目
    /// </summary>
    /// <param name="hostType">宿主类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="owned">收集到的条目与事件源</param>
    private static void CollectOwnedEventSources(Type hostType, FurionCacheEvictionContext context,
        ILogger? logger, List<(object Entry, EventSource Source)> owned)
    {
        var eventSourcesField = hostType.GetField(EventSourcesFieldName, StaticMembers);
        if (eventSourcesField?.GetValue(null) is not IEnumerable entries || entries is string)
        {
            ReportMissingTarget(context, logger, EventSourceListTargetName);
            return;
        }

        var candidates = new List<(object Entry, EventSource Source)>();
        foreach (var entry in entries)
        {
            var source = entry switch
            {
                EventSource direct => direct,
                WeakReference<EventSource> weak when weak.TryGetTarget(out var target) => target,
                WeakReference { Target: EventSource weakTarget } => weakTarget,
                _ => null
            };

            if (source is null)
            {
                continue;
            }

            if (OwnedByContext(source.GetType(), context.LoadContext) ||
                OwnedByAssembly(source.GetType(), context.PluginAssembly))
            {
                candidates.Add((entry, source));
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        if (entries is not IList list)
        {
            ReportFailure(context, logger,
                $"{EventSourceListTargetName} is {entries.GetType().FullName}, which is not a removable list; {candidates.Count} owned event source(s) were not removed");
            return;
        }

        foreach (var candidate in candidates)
        {
            try
            {
                list.Remove(candidate.Entry);
                owned.Add(candidate);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ReportException(context, logger, $"removing an event source from {EventSourceListTargetName}",
                    exception);
            }
        }
    }

    /// <summary>
    /// 释放收集到的监听器
    /// </summary>
    /// <param name="listeners">监听器</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>释放数量</returns>
    private static int DisposeListeners(List<EventListener> listeners, FurionCacheEvictionContext context,
        ILogger? logger)
    {
        var removed = 0;
        foreach (var listener in listeners)
        {
            try
            {
                listener.Dispose();
                removed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ReportException(context, logger,
                    $"disposing runtime event listener {listener.GetType().FullName}", exception);
            }
        }

        return removed;
    }

    /// <summary>
    /// 释放收集到的事件源
    /// </summary>
    /// <param name="sources">条目与事件源</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>释放数量</returns>
    private static int DisposeEventSources(List<(object Entry, EventSource Source)> sources,
        FurionCacheEvictionContext context, ILogger? logger)
    {
        var removed = 0;
        foreach (var (_, source) in sources)
        {
            try
            {
                source.Dispose();
                removed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ReportException(context, logger, $"disposing runtime event source {source.GetType().FullName}",
                    exception);
            }
        }

        return removed;
    }

    /// <summary>
    /// 取锚点日志记录器
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <returns>日志记录器，没有日志服务时返回空</returns>
    private static ILogger? ResolveLogger(FurionCacheEvictionContext context)
    {
        return context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
    }

    /// <summary>
    /// 登记释放失败原因并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="reason">失败原因</param>
    private static void ReportFailure(FurionCacheEvictionContext context, ILogger? logger, string reason)
    {
        context.ReportFailure(reason);
        logger?.LogWarning(
            "Runtime event listener cache eviction of plugin {PluginId} failed: {Reason}; the removed plugin assembly may stay referenced until the process restarts.",
            context.PluginId, reason);
    }

    /// <summary>
    /// 登记异常并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="target">出错的对象描述</param>
    /// <param name="exception">异常</param>
    private static void ReportException(FurionCacheEvictionContext context, ILogger? logger, string target,
        Exception exception)
    {
        var reason = $"{target} failed with {exception.GetType().Name}: {exception.Message}";
        context.ReportFailure(reason);
        logger?.LogWarning(exception,
            "Runtime event listener cache eviction of plugin {PluginId} failed while {Target}; the removed plugin assembly may stay referenced until the process restarts.",
            context.PluginId, target);
    }

    /// <summary>
    /// 登记取不到的必需目标并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="target">目标全名</param>
    private static void ReportMissingTarget(FurionCacheEvictionContext context, ILogger? logger, string target)
    {
        context.ReportMissingTarget(target);
        logger?.LogWarning(
            "Runtime event listener cache eviction of plugin {PluginId} could not resolve required target {Target}; the removed plugin assembly may stay referenced until the process restarts.",
            context.PluginId, target);
    }
}
