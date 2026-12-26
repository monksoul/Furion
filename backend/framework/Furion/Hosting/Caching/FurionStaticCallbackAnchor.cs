// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理宿主静态事件与静态回调
/// </summary>
/// <remarks>
/// 只剔除属于被卸载插件的处理器，其他订阅者保留。
/// 扫描已知宿主类型的静态委托字段、委托键字典字段与进程级实例事件。
/// 字段读取或改写失败时登记失败并写日志。
/// </remarks>
internal sealed class FurionStaticCallbackAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 清理静态事件、静态回调与进程级实例事件里的插件处理器
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var removed = 0;

        foreach (var field in FurionStaticCallbackReflection.GetStaticHostFields())
        {
            try
            {
                var value = field.GetValue(null);
                if (value is null)
                {
                    continue;
                }

                if (typeof(Delegate).IsAssignableFrom(field.FieldType))
                {
                    removed += EvictHandlers(field, null, context, logger);
                }
                else if (value is IDictionary dictionary && FurionStaticCallbackReflection.IsDelegateKeyedDictionary(field, value))
                {
                    removed += EvictDelegateDictionary(field, dictionary, context, logger);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"static callback field {field.DeclaringType?.FullName}.{field.Name} failed with {exception.GetType().Name}");
                logger?.LogDebug(exception, "Removing plugin {PluginId} handlers from {TypeName}.{FieldName} failed; the assembly may stay referenced until the process restarts.", context.PluginId, field.DeclaringType?.FullName, field.Name);
            }
        }

        foreach (var (name, _, target) in FurionStaticCallbackReflection.GetInstanceHosts())
        {
            foreach (var field in GatherInstanceFields(target.GetType()))
            {
                if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
                {
                    continue;
                }

                try
                {
                    removed += EvictHandlers(field, target, context, logger);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    context.ReportFailure($"{name}.{field.Name} callback field failed with {exception.GetType().Name}");
                    logger?.LogDebug(exception, "Removing plugin {PluginId} handlers from {TypeName}.{FieldName} failed; the assembly may stay referenced until the process restarts.", context.PluginId, name, field.Name);
                }
            }
        }

        if (removed > 0)
        {
            logger?.LogDebug("Removed {Count} static event handler or handlers of plugin {PluginId}.", removed, context.PluginId);
        }
    }

    /// <summary>
    /// 剔除委托键字典里属于插件的订阅
    /// </summary>
    /// <param name="field">字典字段</param>
    /// <param name="dictionary">字典值</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <returns>移除条目数</returns>
    private static int EvictDelegateDictionary(FieldInfo field, IDictionary dictionary, FurionCacheEvictionContext context, ILogger? logger)
    {
        var concurrent = IsSafeForConcurrentMutation(dictionary);
        var syncObject = concurrent ? null : FindSourceLock(field);
        if (!concurrent && syncObject is null)
        {
            if (ContainsContextOwnedKeys(dictionary, context.LoadContext))
            {
                context.ReportFailure($"static callback dictionary {field.DeclaringType?.FullName}.{field.Name} is not thread-safe");
            }

            return 0;
        }

        if (syncObject is not null)
        {
            Monitor.Enter(syncObject);
        }

        try
        {
            var ownedKeys = new List<object>();
            foreach (var key in dictionary.Keys)
            {
                if (key is not null && KeyReferencesContext(key, context.LoadContext))
                {
                    ownedKeys.Add(key);
                }
            }

            var removed = 0;
            foreach (var key in ownedKeys)
            {
                try
                {
                    dictionary.Remove(key);
                    removed++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    context.ReportFailure($"removing an entry from {field.DeclaringType?.FullName}.{field.Name} failed with {exception.GetType().Name}");
                }
            }

            if (removed > 0)
            {
                logger?.LogDebug("Removed {Count} static callback subscriber or subscribers from {TypeName}.{FieldName} of plugin {PluginId}.", removed, field.DeclaringType?.FullName, field.Name, context.PluginId);
            }

            return removed;
        }
        finally
        {
            if (syncObject is not null)
            {
                Monitor.Exit(syncObject);
            }
        }
    }

    /// <summary>
    /// 取字段所属类型的订阅锁对象
    /// </summary>
    /// <param name="field">静态字典字段</param>
    /// <returns>锁对象，未找到时为空</returns>
    private static object? FindSourceLock(FieldInfo field)
    {
        var declaringType = field.DeclaringType;
        if (declaringType is null)
        {
            return null;
        }

        foreach (var fieldName in new[] { "s_globalLock", "s_lockObject", "s_lock" })
        {
            try
            {
                if (declaringType.GetField(fieldName, StaticMembers)?.GetValue(null) is { } syncObject)
                {
                    return syncObject;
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
    /// 剔除单个委托字段里属于插件的处理器
    /// </summary>
    /// <param name="field">委托字段</param>
    /// <param name="target">字段所在实例，静态字段为空</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <returns>移除处理器数</returns>
    private static int EvictHandlers(FieldInfo field, object? target, FurionCacheEvictionContext context, ILogger? logger)
    {
        if (field.GetValue(target) is not Delegate handlers)
        {
            return 0;
        }

        var remaining = RemoveOwnedHandlers(handlers, context.LoadContext);
        if (ReferenceEquals(remaining, handlers))
        {
            return 0;
        }

        field.SetValue(target, remaining);
        var removed = handlers.GetInvocationList().Length - (remaining?.GetInvocationList().Length ?? 0);
        logger?.LogDebug("Removed {Count} handler or handlers from {TypeName}.{FieldName} of plugin {PluginId}.", removed, field.DeclaringType?.FullName, field.Name, context.PluginId);
        return removed;
    }
}
