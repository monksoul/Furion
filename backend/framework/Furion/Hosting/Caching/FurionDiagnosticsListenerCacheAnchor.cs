// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理运行时诊断监听器静态表
/// </summary>
/// <remarks>
/// 移除回调引用被卸载插件的诊断监听器。
/// 取不到运行时私有锁对象时登记失败并写警告日志，不改写静态表。
/// </remarks>
internal sealed class FurionDiagnosticsListenerCacheAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 承载监听器静态列表的宿主类型全名
    /// </summary>
    private static readonly string[] s_listenerHostTypeNames =
    [
        "System.Diagnostics.ActivitySource",
        "System.Diagnostics.Metrics.MeterListener"
    ];

    /// <summary>
    /// 监听器静态表锁在其他类型上的映射
    /// </summary>
    private static readonly (string HostTypeName, string CollectionFieldName, string LockTypeName, string LockMemberName)[] s_runtimeLockMembers =
    [
        ("System.Diagnostics.Metrics.MeterListener", "s_allStartedListeners", "System.Diagnostics.Metrics.Instrument", "SyncObject")
    ];

    /// <summary>
    /// 写时复制集合的数组字段名
    /// </summary>
    private const string VolatileArrayFieldName = "_volatileArray";

    /// <summary>
    /// 宿主类型上锁字段的名字后缀
    /// </summary>
    private const string LockFieldSuffix = "Lock";

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = ResolveLogger(context);
        var removed = 0;
        foreach (var typeName in s_listenerHostTypeNames)
        {
            var hostType = FindTypeByName(typeName);
            if (hostType is null)
            {
                ReportMissingTarget(context, logger, typeName);
                continue;
            }

            removed += EvictHost(hostType, context, logger);
        }

        if (removed > 0)
        {
            logger?.LogDebug("Removed {Count} diagnostics listener or listeners of plugin {PluginId}.", removed,
                context.PluginId);
        }
    }

    /// <summary>
    /// 清理宿主类型上的监听器静态表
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
    /// 清理宿主类型上的监听器静态表
    /// </summary>
    /// <remarks>
    /// 读取、枚举、移除或替换异常都登记为失败。
    /// </remarks>
    /// <param name="hostType">宿主类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>移除数量</returns>
    private static int EvictHost(Type hostType, FurionCacheEvictionContext context, ILogger? logger)
    {
        var removed = 0;
        var lockUnavailableReported = false;
        foreach (var field in hostType.GetFields(StaticMembers))
        {
            try
            {
                var value = field.GetValue(null);
                var enumerable = AsEnumerable(value);
                if (enumerable is null || !ContainsOwnedListener(enumerable, context.LoadContext))
                {
                    continue;
                }

                var syncObject = ResolveLockObject(hostType, field.Name, value!);
                if (syncObject is null)
                {
                    if (!lockUnavailableReported)
                    {
                        ReportFailure(context, logger,
                            $"lock object of {hostType.FullName} listener tables is unavailable; the listener tables were left unchanged");
                        lockUnavailableReported = true;
                    }

                    continue;
                }

                try
                {
                    Monitor.Enter(syncObject);
                    try
                    {
                        removed += RemoveOwnedListeners(value!, enumerable, context, logger, hostType);
                    }
                    finally
                    {
                        Monitor.Exit(syncObject);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    ReportException(context, logger,
                        $"clearing listener table {hostType.FullName}.{field.Name}", exception);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ReportException(context, logger, $"reading listener table {hostType.FullName}.{field.Name}", exception);
            }
        }

        return removed;
    }

    /// <summary>
    /// 判断集合里是否有归属插件的监听器
    /// </summary>
    /// <param name="items">集合快照</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>存在归属插件的监听器时返回真</returns>
    private static bool ContainsOwnedListener(IEnumerable items, AssemblyLoadContext loadContext)
    {
        foreach (var item in items)
        {
            if (item is not null && ListenerReferencesContext(item, loadContext))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 从集合里移除回调引用插件的监听器
    /// </summary>
    /// <param name="collection">监听器集合</param>
    /// <param name="items">集合快照</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="hostType">宿主类型</param>
    /// <returns>移除数量</returns>
    private static int RemoveOwnedListeners(object collection, IEnumerable items, FurionCacheEvictionContext context,
        ILogger? logger, Type hostType)
    {
        if (TryRemoveFromVolatileArray(collection, context.LoadContext, out var removedFromArray, out var failure))
        {
            if (failure is not null)
            {
                ReportFailure(context, logger, failure);
            }

            return removedFromArray;
        }

        var snapshot = items.Cast<object?>().Where(static item => item is not null).Select(static item => item!)
            .ToArray();
        var owned = snapshot.Where(item => ListenerReferencesContext(item, context.LoadContext)).ToArray();
        if (owned.Length == 0)
        {
            return 0;
        }

        var remove = ResolveRemoval(collection, owned[0].GetType());
        if (remove is null)
        {
            ReportFailure(context, logger,
                $"listener collection {collection.GetType().FullName} on {hostType.FullName} has no supported removal kind; {owned.Length} owned listener(s) were not removed");
            return 0;
        }

        var removed = 0;
        foreach (var item in owned)
        {
            try
            {
                var outcome = remove.Invoke(collection, [item]);
                if (remove.ReturnType != typeof(void) && outcome is not true)
                {
                    ReportFailure(context, logger,
                        $"removing a listener from {collection.GetType().FullName} on {hostType.FullName} reported failure; the listener may still be registered");
                    continue;
                }

                removed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                ReportException(context, logger,
                    $"removing a listener from {collection.GetType().FullName} on {hostType.FullName}", exception);
            }
        }

        return removed;
    }

    /// <summary>
    /// 把宿主类型上的集合字段转成可枚举视图
    /// </summary>
    /// <param name="value">集合字段值</param>
    /// <returns>可枚举视图，不是集合时返回空</returns>
    private static IEnumerable? AsEnumerable(object? value)
    {
        switch (value)
        {
            case null or string or IDictionary:
                return null;
            case IEnumerable plain:
                return plain;
        }

        var volatileArray = value.GetType().GetField(VolatileArrayFieldName, InstanceMembers)?.GetValue(value);
        if (volatileArray is IEnumerable copyOnWrite)
        {
            return copyOnWrite;
        }

        var generic = value.GetType()
            .GetInterfaces()
            .FirstOrDefault(static contract =>
                contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        return generic?.GetMethod("GetEnumerator")?.Invoke(value, null) is IEnumerator enumerator
            ? Materialize(enumerator)
            : null;
    }

    /// <summary>
    /// 把枚举器物化成可重复枚举的快照
    /// </summary>
    /// <remarks>
    /// 枚举器由本方法释放。
    /// </remarks>
    /// <param name="enumerator">枚举器</param>
    /// <returns>条目快照</returns>
    private static List<object?> Materialize(IEnumerator enumerator)
    {
        var items = new List<object?>();
        try
        {
            while (enumerator.MoveNext())
            {
                items.Add(enumerator.Current);
            }
        }
        finally
        {
            (enumerator as IDisposable)?.Dispose();
        }

        return items;
    }

    /// <summary>
    /// 解析集合的移除方法
    /// </summary>
    /// <param name="collection">集合实例</param>
    /// <param name="itemType">元素运行时类型，空时按集合自身查找</param>
    /// <returns>移除方法，未找到返回空</returns>
    private static MethodInfo? ResolveRemoval(object collection, Type? itemType)
    {
        var contract = collection.GetType()
            .GetInterfaces()
            .FirstOrDefault(static candidate =>
                candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(ICollection<>));
        var remove = contract?.GetMethod("Remove");
        if (remove != null)
        {
            return remove;
        }

        return collection.GetType()
            .GetMethods(InstanceMembers)
            .FirstOrDefault(method => string.Equals(method.Name, "Remove", StringComparison.Ordinal)
                                      && method.GetParameters().Length == 1
                                      && !method.IsGenericMethodDefinition
                                      && (itemType is null || method.GetParameters()[0].ParameterType
                                          .IsAssignableFrom(itemType)));
    }

    /// <summary>
    /// 判断监听器上的委托是否引用指定上下文
    /// </summary>
    /// <param name="listener">监听器实例</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>引用插件时返回真</returns>
    private static bool ListenerReferencesContext(object listener, AssemblyLoadContext loadContext)
    {
        foreach (var field in listener.GetType().GetFields(InstanceMembers))
        {
            if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
            {
                continue;
            }

            object? value;
            try
            {
                value = field.GetValue(listener);
            }
            catch (Exception)
            {
                continue;
            }

            if (value is Delegate callback && DelegateReferencesContext(callback, loadContext))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 解析监听器集合的锁对象
    /// </summary>
    /// <param name="hostType">宿主类型</param>
    /// <param name="fieldName">集合字段名</param>
    /// <param name="collection">集合实例</param>
    /// <returns>锁对象，未找到返回空</returns>
    private static object? ResolveLockObject(Type hostType, string fieldName, object collection)
    {
        if (FindLockObject(collection) is { } collectionLock)
        {
            return collectionLock;
        }

        var namedField = hostType.GetField(fieldName + LockFieldSuffix, StaticMembers);
        if (namedField is not null)
        {
            try
            {
                if (namedField.GetValue(null) is { } namedLock)
                {
                    return namedLock;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        if (FindLockObject(hostType) is { } hostLock)
        {
            return hostLock;
        }

        return FindRuntimeLockObject(hostType, fieldName);
    }

    /// <summary>
    /// 按运行时锁映射解析别的类型上承载的锁对象
    /// </summary>
    /// <param name="hostType">宿主类型</param>
    /// <param name="fieldName">集合字段名</param>
    /// <returns>锁对象，映射取不到返回空</returns>
    private static object? FindRuntimeLockObject(Type hostType, string fieldName)
    {
        foreach (var (hostTypeName, collectionFieldName, lockTypeName, lockMemberName) in s_runtimeLockMembers)
        {
            if (!string.Equals(hostTypeName, hostType.FullName, StringComparison.Ordinal) ||
                !string.Equals(collectionFieldName, fieldName, StringComparison.Ordinal))
            {
                continue;
            }

            var lockType = FindTypeByName(lockTypeName);
            if (lockType is null)
            {
                return null;
            }

            try
            {
                if (lockType.GetProperty(lockMemberName, StaticMembers) is { } lockProperty &&
                    lockProperty.GetIndexParameters().Length == 0)
                {
                    return lockProperty.GetValue(null);
                }

                return lockType.GetField(lockMemberName, StaticMembers)?.GetValue(null);
            }
            catch (Exception)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// 找宿主类型或集合实例上的锁对象字段
    /// </summary>
    /// <param name="hostType">宿主类型或集合实例</param>
    /// <returns>锁对象，未找到返回空</returns>
    private static object? FindLockObject(object hostType)
    {
        var isInstance = hostType is not Type;
        var fields = isInstance
            ? hostType.GetType().GetFields(InstanceMembers)
            : ((Type)hostType).GetFields(StaticMembers);

        foreach (var field in fields)
        {
            if (field.FieldType != typeof(object) || !field.Name.Contains("Lock", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                if (field.GetValue(isInstance ? hostType : null) is { } value)
                {
                    return value;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// 按写时复制数组字段移除归属插件的监听器
    /// </summary>
    /// <param name="collection">集合实例</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="removed">移除数量</param>
    /// <param name="failure">失败原因，成功或无需移除时为空</param>
    /// <returns>处理过返回真，不是写时复制集合返回假</returns>
    private static bool TryRemoveFromVolatileArray(object collection, AssemblyLoadContext loadContext, out int removed,
        out string? failure)
    {
        removed = 0;
        failure = null;
        var arrayField = collection.GetType().GetField(VolatileArrayFieldName, InstanceMembers);
        if (arrayField is null)
        {
            return false;
        }

        if (arrayField.GetValue(collection) is not Array array)
        {
            failure =
                $"copy-on-write listener collection {collection.GetType().FullName} exposes a non-array {VolatileArrayFieldName}; the listeners were left unchanged";
            return true;
        }

        var kept = array.Cast<object?>()
            .Where(item => item is null || !ListenerReferencesContext(item, loadContext))
            .ToArray();
        if (kept.Length == array.Length)
        {
            return true;
        }

        Array replacement;
        try
        {
            var elementType = array.GetType().GetElementType()!;
            replacement = Array.CreateInstance(elementType, kept.Length);
            for (var index = 0; index < kept.Length; index++)
            {
                replacement.SetValue(kept[index], index);
            }

            arrayField.SetValue(collection, replacement);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            failure =
                $"replacing the copy-on-write listener array of {collection.GetType().FullName} failed with {exception.GetType().Name}: {exception.Message}";
            return true;
        }

        if (arrayField.GetValue(collection) is not Array current || !ReferenceEquals(current, replacement))
        {
            failure =
                $"replacing the copy-on-write listener array of {collection.GetType().FullName} did not take effect; the listeners were left unchanged";
            return true;
        }

        removed = array.Length - kept.Length;
        return true;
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
    /// 登记失败原因并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="reason">失败原因</param>
    private static void ReportFailure(FurionCacheEvictionContext context, ILogger? logger, string reason)
    {
        context.ReportFailure(reason);
        logger?.LogWarning(
            "Diagnostics listener cache eviction of plugin {PluginId} failed: {Reason}; the removed plugin assembly may stay referenced until the process restarts.",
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
            "Diagnostics listener cache eviction of plugin {PluginId} failed while {Target}; the removed plugin assembly may stay referenced until the process restarts.",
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
            "Diagnostics listener cache eviction of plugin {PluginId} could not resolve required target {Target}; the removed plugin assembly may stay referenced until the process restarts.",
            context.PluginId, target);
    }
}
