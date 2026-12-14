// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using Microsoft.Extensions.Options;
using System.Collections;
using System.Text.Json.Serialization.Metadata;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理 JSON 序列化缓存条目
/// </summary>
/// <remarks>
/// 插件卸载时只清归属被卸载插件的条目，宿主与其他插件的条目保留。
/// 必需目标取不到时记为剔除失败，其余情况只告警不抛出。
/// 运行时共享选项的根缓存槽只清插件类型。
/// </remarks>
internal sealed class FurionJsonCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.JsonCache);
        var optionsCount = 0;
        var seen = new HashSet<JsonSerializerOptions>(ReferenceEqualityComparer.Instance);
        foreach (var options in ResolveJsonSerializerOptions(context.Services).Concat(EnumerateTrackedJsonOptions()))
        {
            if (!seen.Add(options))
            {
                continue;
            }

            optionsCount++;
            try
            {
                EvictOneJsonOptions(options, context, logger);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger?.LogWarning(exception, "Clearing a JSON type cache of plugin {PluginId} failed; the assembly may stay referenced until the process restarts.", context.PluginId);
            }
        }

        FurionJsonSerializer.ResetPlatformOptions();
        EvictJsonReflectionEmitCache(context, logger);
        logger?.LogDebug("JSON cache eviction of plugin {PluginId} inspected {OptionsCount} serializer options instance or instances.", context.PluginId, optionsCount);
    }

    /// <summary>
    /// 枚举运行时跟踪的 JSON 序列化选项
    /// </summary>
    /// <remarks>
    /// 反射目标取不到时返回空，不影响常规选项清理。
    /// </remarks>
    /// <returns>仍然存活的选项实例序列</returns>
    internal static IEnumerable<JsonSerializerOptions> EnumerateTrackedJsonOptions()
    {
        var trackedType = typeof(JsonSerializerOptions).GetNestedType("TrackedOptionsInstances", BindingFlags.NonPublic);
        if (trackedType?.GetProperty("All", StaticMembers)?.GetValue(null) is IEnumerable entries)
        {
            foreach (var entry in entries)
            {
                JsonSerializerOptions? options = null;
                try
                {
                    options = entry?.GetType().GetProperty("Key", InstanceMembers)?.GetValue(entry) as JsonSerializerOptions;
                }
                catch (Exception)
                {
                }

                if (options is not null)
                {
                    yield return options;
                }
            }
        }

        foreach (var options in EnumerateTrackedCachingContexts())
        {
            yield return options;
        }
    }

    /// <summary>
    /// 枚举运行时跟踪的选项缓存上下文
    /// </summary>
    /// <remarks>
    /// 跟踪表按弱引用保存上下文，取不到目标的条目跳过。
    /// </remarks>
    /// <returns>仍然存活的选项实例序列</returns>
    private static IEnumerable<JsonSerializerOptions> EnumerateTrackedCachingContexts()
    {
        var trackedType = typeof(JsonSerializerOptions).GetNestedType("TrackedCachingContexts", BindingFlags.NonPublic);
        if (trackedType?.GetField("s_trackedContexts", StaticMembers)?.GetValue(null) is not IEnumerable entries)
        {
            yield break;
        }

        foreach (var entry in entries)
        {
            if (ReadTrackedContext(entry) is not { } context)
            {
                continue;
            }

            if (context.GetType().GetProperty("Options", InstanceMembers)?.GetValue(context) is JsonSerializerOptions options)
            {
                yield return options;
            }
        }
    }

    /// <summary>
    /// 读取弱引用里的选项缓存上下文
    /// </summary>
    /// <param name="entry">跟踪表里的弱引用条目</param>
    /// <returns>缓存上下文，目标已回收或读取失败时为空</returns>
    private static object? ReadTrackedContext(object? entry)
    {
        if (entry is null)
        {
            return null;
        }

        try
        {
            var tryGetTarget = entry.GetType().GetMethod("TryGetTarget", InstanceMembers);
            if (tryGetTarget is null)
            {
                return null;
            }

            var arguments = new object?[] { null };
            return tryGetTarget.Invoke(entry, arguments) is true ? arguments[0] : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 收集宿主使用的 JSON 序列化选项
    /// </summary>
    /// <param name="services">宿主服务提供器</param>
    /// <returns>JSON 序列化选项集合</returns>
    private static IReadOnlyList<JsonSerializerOptions> ResolveJsonSerializerOptions(IServiceProvider services)
    {
        var seen = new HashSet<JsonSerializerOptions>();
        var mvcOptions = ResolveOptionsValue(services, FurionCacheAnchorTargets.MvcOptions);
        if (mvcOptions is not null)
        {
            foreach (var memberName in new[] { "OutputFormatters", "InputFormatters" })
            {
                if (mvcOptions.GetType().GetProperty(memberName, InstanceMembers)?.GetValue(mvcOptions) is not
                    IEnumerable formatters)
                {
                    continue;
                }

                foreach (var formatter in formatters)
                {
                    CollectOptionsFromObject(formatter, seen);
                }
            }
        }

        foreach (var holderTypeName in new[]
                 {
                     FurionCacheAnchorTargets.MvcJsonOptions,
                     FurionCacheAnchorTargets.HttpJsonOptions
                 })
        {
            CollectOptionsFromObject(ResolveOptionsValue(services, holderTypeName), seen);
        }

        return [.. seen];
    }

    /// <summary>
    /// 解析指定选项类型的已配置值
    /// </summary>
    /// <param name="services">宿主服务提供器</param>
    /// <param name="optionsFullName">选项类型全名</param>
    /// <returns>选项值，未注册返回空</returns>
    private static object? ResolveOptionsValue(IServiceProvider services, string optionsFullName)
    {
        var optionsType = FindTypeByName(optionsFullName);
        if (optionsType is null)
        {
            return null;
        }

        var optionsInterface = typeof(IOptions<>).MakeGenericType(optionsType);
        var holder = services.GetService(optionsInterface);
        return holder is null ? null : optionsInterface.GetProperty("Value")?.GetValue(holder);
    }

    /// <summary>
    /// 收集对象引用的 JSON 序列化选项
    /// </summary>
    /// <param name="source">待检查对象</param>
    /// <param name="seen">已收集选项集合</param>
    private static void CollectOptionsFromObject(object? source, HashSet<JsonSerializerOptions> seen)
    {
        if (source is null)
        {
            return;
        }

        var type = source.GetType();
        foreach (var property in type.GetProperties(InstanceMembers))
        {
            if (property.PropertyType == typeof(JsonSerializerOptions) && property.GetValue(source) is JsonSerializerOptions options)
            {
                seen.Add(options);
            }
        }

        foreach (var field in GatherInstanceFields(type))
        {
            if (field.FieldType == typeof(JsonSerializerOptions) && field.GetValue(source) is JsonSerializerOptions options)
            {
                seen.Add(options);
            }
        }
    }

    /// <summary>
    /// 剔除单个选项契约上下文里的插件类型条目
    /// </summary>
    /// <param name="options">JSON 序列化选项</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictOneJsonOptions(JsonSerializerOptions options, FurionCacheEvictionContext context, ILogger? logger)
    {
        var loadContext = context.LoadContext;
        var pluginId = context.PluginId;
        var removed = 0;
        foreach (var cachingContext in EnumerateCachingContexts(options))
        {
            var before = ReadCachingContextCount(cachingContext);
            var removedInContext = 0;
            foreach (var field in GatherInstanceFields(cachingContext.GetType()))
            {
                if (!IsConcurrentDictionary(field.FieldType) || field.FieldType.GetGenericArguments()[0] != typeof(Type))
                {
                    continue;
                }

                if (field.GetValue(cachingContext) is IDictionary dictionary)
                {
                    removedInContext += RemoveTypeKeyedEntriesOwnedBy(dictionary, field.FieldType, loadContext, context.PluginAssembly);
                }
            }

            removed += removedInContext;
            var after = ReadCachingContextCount(cachingContext);
            logger?.LogDebug(
                "JSON type cache of plugin {PluginId} in {OptionsType}: {Before} entry or entries before eviction, {After} after, {Removed} removed.",
                pluginId,
                options.GetType().FullName,
                before,
                after,
                removedInContext);
        }

        removed += ClearRootTypeInfoSlots(options, context, logger);
        logger?.LogDebug("JSON type cache eviction of plugin {PluginId} in {OptionsType} removed {Removed} entry or entries.", pluginId, options.GetType().FullName, removed);
    }

    /// <summary>
    /// 清空选项上持有插件类型的字段
    /// </summary>
    /// <remarks>
    /// 运行时共享选项也只清插件类型的槽，其余槽不变。
    /// </remarks>
    /// <param name="options">JSON 序列化选项</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <returns>清空的槽数量</returns>
    private static int ClearRootTypeInfoSlots(JsonSerializerOptions options, FurionCacheEvictionContext context, ILogger? logger)
    {
        var pluginId = context.PluginId;
        var removed = 0;
        foreach (var fieldName in new[] { "_lastTypeInfo", "_objectTypeInfo" })
        {
            var field = typeof(JsonSerializerOptions).GetField(fieldName, InstanceMembers);
            if (field is null)
            {
                logger?.LogDebug("JSON serializer options field {FieldName} was not found; no root type slot is cleared for plugin {PluginId}.", fieldName, pluginId);
                continue;
            }

            if (field.GetValue(options) is not JsonTypeInfo typeInfo || !OwnedByPlugin(typeInfo.Type, context))
            {
                continue;
            }

            field.SetValue(options, null);
            removed++;
            logger?.LogDebug("JSON serializer options field {FieldName} of plugin {PluginId} held {TypeName}; the slot was cleared.", fieldName, pluginId, typeInfo.Type.FullName);
        }

        return removed;
    }

    /// <summary>
    /// 读取契约上下文的缓存条目数
    /// </summary>
    /// <param name="cachingContext">契约上下文</param>
    /// <returns>条目数，读取失败返回 -1</returns>
    private static int ReadCachingContextCount(object cachingContext)
    {
        return cachingContext.GetType().GetProperty("Count", InstanceMembers)?.GetValue(cachingContext) is int count ? count : -1;
    }

    /// <summary>
    /// 枚举 JSON 选项引用的全部契约上下文
    /// </summary>
    /// <param name="options">JSON 序列化选项</param>
    /// <returns>契约上下文序列</returns>
    private static IEnumerable<object> EnumerateCachingContexts(JsonSerializerOptions options)
    {
        var optionsType = typeof(JsonSerializerOptions);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var property in optionsType.GetProperties(InstanceMembers))
        {
            if (property.PropertyType.Name.Contains("CachingContext", StringComparison.Ordinal) && property.GetValue(options) is { } fromProperty && seen.Add(fromProperty))
            {
                yield return fromProperty;
            }
        }

        foreach (var field in GatherInstanceFields(optionsType))
        {
            if (field.FieldType.Name.Contains("CachingContext", StringComparison.Ordinal) && field.GetValue(options) is { } fromField && seen.Add(fromField))
            {
                yield return fromField;
            }
        }
    }

    /// <summary>
    /// 剔除动态发射访问器缓存里的插件条目
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void EvictJsonReflectionEmitCache(FurionCacheEvictionContext context, ILogger? logger)
    {
        var loadContext = context.LoadContext;
        var pluginId = context.PluginId;
        var accessorType = FindTypeByName(FurionCacheAnchorTargets.ReflectionEmitCachingMemberAccessor);
        if (accessorType is null)
        {
            context.ReportMissingTarget(FurionCacheAnchorTargets.ReflectionEmitCachingMemberAccessor);
            return;
        }

        var removed = 0;
        var accessors = 0;
        foreach (var accessor in EnumerateStaticReflectionEmitAccessors(accessorType))
        {
            accessors++;
            try
            {
                removed += EvictOneReflectionEmitAccessor(accessor, accessorType, loadContext);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger?.LogWarning(exception, "Clearing the JSON reflection emit cache of plugin {PluginId} failed; the assembly may stay referenced until the process restarts.", pluginId);
            }
        }

        logger?.LogDebug("JSON reflection emit cache eviction of plugin {PluginId} inspected {AccessorCount} accessor or accessors and removed {Removed} entry or entries.", pluginId, accessors, removed);
    }

    /// <summary>
    /// 枚举进程级静态表持有的动态发射访问器
    /// </summary>
    /// <param name="accessorType">动态发射访问器类型</param>
    /// <returns>访问器序列</returns>
    private static IEnumerable<object> EnumerateStaticReflectionEmitAccessors(Type accessorType)
    {
        var seen = new HashSet<object>();

        var resolverType = FindTypeByName(FurionCacheAnchorTargets.DefaultJsonTypeInfoResolver);
        if (resolverType?.GetField("s_memberAccessor", StaticMembers)?.GetValue(null) is { } directAccessor
            && accessorType.IsInstanceOfType(directAccessor)
            && seen.Add(directAccessor))
        {
            yield return directAccessor;
        }

        foreach (var type in GetAccessibleTypes(accessorType.Assembly))
        {
            foreach (var field in type.GetFields(StaticMembers))
            {
                object? value;
                try
                {
                    value = field.GetValue(null);
                }
                catch (Exception)
                {
                    continue;
                }

                if (value is null)
                {
                    continue;
                }

                if (accessorType.IsInstanceOfType(value))
                {
                    if (seen.Add(value))
                    {
                        yield return value;
                    }

                    continue;
                }

                if (field.FieldType == typeof(string) || value is not IEnumerable enumerable)
                {
                    continue;
                }

                foreach (var element in enumerable)
                {
                    if (element is not null && accessorType.IsInstanceOfType(element) && seen.Add(element))
                    {
                        yield return element;
                    }
                }
            }
        }
    }

    /// <summary>
    /// 剔除单个动态发射访问器缓存里的插件条目
    /// </summary>
    /// <param name="accessor">动态发射访问器实例</param>
    /// <param name="accessorType">动态发射访问器类型</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>移除条目数</returns>
    private static int EvictOneReflectionEmitAccessor(object accessor, Type accessorType, AssemblyLoadContext loadContext)
    {
        if (accessorType.GetField("_cache", InstanceMembers)?.GetValue(accessor) is not { } cacheBox)
        {
            return 0;
        }

        if (cacheBox.GetType().GetField("_cache", InstanceMembers)?.GetValue(cacheBox) is not IDictionary dictionary)
        {
            return 0;
        }

        var dictionaryType = dictionary.GetType();
        if (!dictionaryType.IsGenericType || dictionaryType.GetGenericTypeDefinition() != typeof(ConcurrentDictionary<,>))
        {
            return 0;
        }

        var keyType = dictionaryType.GetGenericArguments()[0];
        var valueType = dictionaryType.GetGenericArguments()[1];
        var tryRemove = dictionaryType.GetMethod("TryRemove", [keyType, valueType.MakeByRefType()]);
        if (tryRemove is null)
        {
            return 0;
        }

        var ownedKeys = new List<object>();
        foreach (var key in dictionary.Keys)
        {
            if (key is not null && KeyReferencesContext(key, loadContext))
            {
                ownedKeys.Add(key);
            }
        }

        var removed = 0;
        foreach (var key in ownedKeys)
        {
            var arguments = new object?[] { key, null };
            if (tryRemove.Invoke(dictionary, arguments) is true)
            {
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// 扫描 JSON 选项里归属指定装载上下文的缓存条目
    /// </summary>
    /// <remarks>
    /// 只读扫描，不清空条目。
    /// 单次扫描有时间上限，到点停止并标记截断。
    /// </remarks>
    /// <param name="loadContext">待检查的装载上下文</param>
    /// <param name="budget">扫描时间上限</param>
    /// <returns>按选项与区域统计的引用明细与是否截断</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    internal static JsonCacheScanResult FindContextReferences(AssemblyLoadContext loadContext, TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(loadContext);
        var references = new List<JsonCacheReference>();
        var truncated = false;
        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, budget.TotalSeconds * Stopwatch.Frequency);
        foreach (var options in EnumerateTrackedJsonOptions())
        {
            if (Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            var optionsName = options.GetType().FullName ?? options.GetType().Name;
            foreach (var fieldName in new[] { "_lastTypeInfo", "_objectTypeInfo" })
            {
                var field = typeof(JsonSerializerOptions).GetField(fieldName, InstanceMembers);
                if (field?.GetValue(options) is JsonTypeInfo typeInfo && OwnedByContext(typeInfo.Type, loadContext))
                {
                    references.Add(new JsonCacheReference(optionsName, fieldName, typeInfo.Type.FullName ?? typeInfo.Type.Name, 1));
                }
            }

            foreach (var cachingContext in EnumerateCachingContexts(options))
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    truncated = true;
                    break;
                }

                foreach (var field in GatherInstanceFields(cachingContext.GetType()))
                {
                    if (!IsConcurrentDictionary(field.FieldType) || field.FieldType.GetGenericArguments()[0] != typeof(Type)
                        || field.GetValue(cachingContext) is not IDictionary dictionary)
                    {
                        continue;
                    }

                    var count = 0;
                    Type? sampleType = null;
                    foreach (var key in dictionary.Keys)
                    {
                        if (key is Type type && OwnedByContext(type, loadContext))
                        {
                            count++;
                            sampleType ??= type;
                        }
                    }

                    if (count > 0)
                    {
                        references.Add(new JsonCacheReference(optionsName, "type cache",
                            sampleType?.FullName ?? field.Name, count));
                    }
                }
            }
        }

        return new JsonCacheScanResult(references, truncated);
    }

    /// <summary>
    /// JSON 选项里引用装载上下文的一处缓存
    /// </summary>
    /// <param name="Options">选项类型全名</param>
    /// <param name="Area">缓存区域，根缓存槽或类型缓存</param>
    /// <param name="Target">缓存的类型或字段名</param>
    /// <param name="Count">命中的条目数</param>
    internal readonly record struct JsonCacheReference(string Options, string Area, string Target, int Count);

    /// <summary>
    /// JSON 选项扫描结果
    /// </summary>
    /// <param name="References">确认引用装载上下文的缓存</param>
    /// <param name="Truncated">是否因时间上限提前结束</param>
    internal sealed record JsonCacheScanResult(IReadOnlyList<JsonCacheReference> References, bool Truncated);
}
