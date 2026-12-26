// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 清理 MVC 类型缓存中插件条目的锚点
/// </summary>
/// <remarks>
/// 插件卸载时清理实例缓存，静态缓存只剔除归属被卸载插件的条目。
/// 缓存字段在框架内部类型里，字段名随版本可能变化，清不到时只告警。
/// 目标取不到或无法安全改写时记为剔除失败，程序集可能保留引用到进程重启。
/// </remarks>
internal sealed partial class FurionMvcCacheAnchor
{
    /// <summary>
    /// 剔除静态类型字典中引用装载上下文的条目
    /// </summary>
    /// <remarks>
    /// 单次扫描与剔除有时间上限，到点停止并记录日志，未清完的等宿主重启回收。
    /// 没有并发写保证的字典只登记失败，不做后台改写。
    /// </remarks>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    internal static void EvictStaticTypeCaches(FurionCacheEvictionContext context, ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        var loadContext = context.LoadContext;
        var fields = GetStaticTypeKeyedDictionaryFields(logger, out var discoveryTruncated);
        if (discoveryTruncated)
        {
            context.ReportFailure("static cache discovery reached its time budget; some framework assemblies were not inspected");
        }

        var removed = 0;
        var truncated = false;
        var deadline = Stopwatch.GetTimestamp() + s_staticEvictionBudgetTicks;
        foreach (var field in fields)
        {
            if (Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            try
            {
                if (field.GetValue(null) is not IDictionary dictionary || IsKnownEmptyDictionary(dictionary))
                {
                    continue;
                }

                if (!IsSafeForConcurrentMutation(dictionary))
                {
                    var dictionaryType = dictionary.GetType();
                    if (!dictionaryType.IsGenericType ||
                        dictionaryType.GetGenericTypeDefinition() != typeof(Dictionary<,>))
                    {
                        logger?.LogDebug("A custom static dictionary is treated as unknown and is not mutated.");
                        continue;
                    }

                    if (DictionaryReferencesContext(dictionary, loadContext))
                    {
                        context.ReportFailure($"static dictionary {field.DeclaringType?.FullName}.{field.Name} is not thread-safe");
                    }

                    continue;
                }

                removed += RemoveTypeKeyedEntries(dictionary, loadContext);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"static dictionary {field.DeclaringType?.FullName}.{field.Name} failed with {exception.GetType().Name}");
                logger?.LogWarning(exception, "Clearing a static type cache failed; the removed plugin assembly may stay referenced until the process restarts.");
            }
        }

        if (truncated)
        {
            context.ReportFailure("static type cache eviction reached its time budget");
        }

        logger?.LogDebug("Static type cache eviction of context {ContextName} inspected {FieldCount} dictionary field or fields and removed {Removed} entry or entries.", loadContext.Name, fields.Length, removed);
    }

    /// <summary>
    /// 判断字典能否在并发读写时安全删除条目
    /// </summary>
    /// <param name="dictionary">待判断字典</param>
    /// <returns>可以安全删除条目时返回真</returns>
    private static bool IsSafeForConcurrentMutation(IDictionary dictionary)
    {
        var type = dictionary.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ConcurrentDictionary<,>))
        {
            return true;
        }

        return dictionary.IsSynchronized;
    }

    /// <summary>
    /// 判断字典是否类型已知且没有条目
    /// </summary>
    /// <remarks>
    /// 自定义字典可能谎报条目数，类型未知时一律逐条检查。
    /// </remarks>
    /// <param name="dictionary">待判断字典</param>
    /// <returns>类型已知且为空时返回真</returns>
    private static bool IsKnownEmptyDictionary(IDictionary dictionary)
    {
        if (dictionary.Count != 0)
        {
            return false;
        }

        var type = dictionary.GetType();
        if (!type.IsGenericType)
        {
            return type == typeof(Hashtable);
        }

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(ConcurrentDictionary<,>) || definition == typeof(Dictionary<,>);
    }

    /// <summary>
    /// 静态类型字典发现缓存的锁
    /// </summary>
    private static readonly Lock s_staticFieldCacheLock = new();

    /// <summary>
    /// 已发现的静态类型字典字段
    /// </summary>
    private static FieldInfo[]? s_staticTypeKeyedDictionaryFields;

    /// <summary>
    /// 发现缓存对应的框架程序集签名
    /// </summary>
    /// <remarks>
    /// 签名只由不可回收的框架与大脑程序集决定，插件装卸不改变签名。
    /// </remarks>
    private static string? s_staticFieldCacheSignature;

    /// <summary>
    /// 扫描完成的程序集的静态类型字典字段
    /// </summary>
    private static readonly ConditionalWeakTable<Assembly, FieldInfo[]> s_staticAssemblyDiscoveryCache = new();

    /// <summary>
    /// 计算框架程序集签名
    /// </summary>
    /// <param name="assemblies">当前已装载程序集</param>
    /// <returns>按名称与版本排序拼接的签名</returns>
    private static string GetFrameworkAssemblySignature(Assembly[] assemblies)
    {
        var names = assemblies
            .Where(static assembly => !assembly.IsCollectible && !assembly.IsDynamic && IsCacheHostAssembly(assembly))
            .Select(static assembly => assembly.GetName())
            .Select(static name => name.Name + ":" + name.Version)
            .OrderBy(static name => name, StringComparer.Ordinal);
        return string.Join("|", names);
    }

    /// <summary>
    /// 发现候选静态字典的时间上限
    /// </summary>
    private static readonly long s_staticDiscoveryBudgetTicks = Stopwatch.Frequency * 3 / 4;

    /// <summary>
    /// 剔除候选静态字典的时间上限
    /// </summary>
    private static readonly long s_staticEvictionBudgetTicks = Stopwatch.Frequency / 2;

    /// <summary>
    /// 取框架程序集里的静态类型字典字段
    /// </summary>
    /// <remarks>
    /// 只扫描不可回收的框架与大脑程序集。
    /// </remarks>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="truncated">发现阶段是否超时截断</param>
    /// <param name="deadline">绝对截止时间戳，默认空时使用默认预算</param>
    /// <returns>静态类型字典字段清单</returns>
    internal static FieldInfo[] GetStaticTypeKeyedDictionaryFields(ILogger? logger, out bool truncated, long? deadline = null)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var signature = GetFrameworkAssemblySignature(assemblies);
        truncated = false;
        var cached = Volatile.Read(ref s_staticTypeKeyedDictionaryFields);
        if (cached is not null && string.Equals(Volatile.Read(ref s_staticFieldCacheSignature), signature, StringComparison.Ordinal))
        {
            return cached;
        }

        lock (s_staticFieldCacheLock)
        {
            cached = s_staticTypeKeyedDictionaryFields;
            if (cached is not null && s_staticFieldCacheSignature == signature)
            {
                return cached;
            }

            var fields = new List<FieldInfo>();
            var discoveryTruncated = false;
            var effectiveDeadline = deadline ?? Stopwatch.GetTimestamp() + s_staticDiscoveryBudgetTicks;
            var scanOrder = assemblies
                .Where(static assembly => !assembly.IsCollectible && !assembly.IsDynamic && IsCacheHostAssembly(assembly))
                .OrderBy(static assembly => assembly.GetName().Name!.StartsWith("Furion", StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(static assembly => assembly.GetName().Name, StringComparer.Ordinal)
                .ToArray();
            foreach (var assembly in scanOrder)
            {
                if (s_staticAssemblyDiscoveryCache.TryGetValue(assembly, out var cachedFields))
                {
                    fields.AddRange(cachedFields);
                    continue;
                }

                if (Stopwatch.GetTimestamp() >= effectiveDeadline)
                {
                    discoveryTruncated = true;
                    break;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = [.. exception.Types.Where(static type => type is not null).Cast<Type>()];
                }
                catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException or NotSupportedException)
                {
                    continue;
                }

                var assemblyFields = new List<FieldInfo>();
                foreach (var type in types)
                {
                    if (Stopwatch.GetTimestamp() >= effectiveDeadline)
                    {
                        discoveryTruncated = true;
                        break;
                    }

                    assemblyFields.AddRange(EnumerateStaticTypeKeyedDictionaries(type));
                }

                if (discoveryTruncated)
                {
                    break;
                }

                var completedFields = assemblyFields.ToArray();
                s_staticAssemblyDiscoveryCache.Add(assembly, completedFields);
                fields.AddRange(completedFields);
            }

            var discovered = fields
                .GroupBy(static field => (field.DeclaringType?.Assembly.GetName().Name ?? string.Empty) + "!" + (field.DeclaringType?.FullName ?? string.Empty) + "." + field.Name, StringComparer.Ordinal)
                .Select(static group => group.First())
                .ToArray();
            truncated = discoveryTruncated;
            if (!discoveryTruncated)
            {
                s_staticTypeKeyedDictionaryFields = discovered;
                s_staticFieldCacheSignature = signature;
            }
            else
            {
                logger?.LogDebug("Static type cache discovery reached its time budget; the partial list is returned once and not cached so a later inspection can retry.");
            }

            return discovered;
        }
    }

    /// <summary>
    /// 判断程序集是否可能持有进程级静态缓存
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>框架或大脑程序集返回真</returns>
    private static bool IsCacheHostAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        return name is not null
            && (name.StartsWith("System.", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.", StringComparison.Ordinal)
                || name.StartsWith("Furion", StringComparison.Ordinal));
    }

    /// <summary>
    /// 收集类型上以类型为键的静态字典字段
    /// </summary>
    /// <param name="holder">字段持有者类型</param>
    /// <returns>静态字典字段序列</returns>
    private static IEnumerable<FieldInfo> EnumerateStaticTypeKeyedDictionaries(Type holder)
    {
        if (holder.IsGenericTypeDefinition)
        {
            yield break;
        }

        FieldInfo[] fields;
        try
        {
            fields = holder.GetFields(StaticMembers);
        }
        catch (TypeLoadException)
        {
            yield break;
        }
        catch (FileNotFoundException)
        {
            yield break;
        }

        foreach (var field in fields)
        {
            if (IsTypeKeyedDictionaryField(field))
            {
                yield return field;
            }
        }
    }

    /// <summary>
    /// 判断字段是否是以类型为键的静态字典
    /// </summary>
    /// <param name="field">字段信息</param>
    /// <returns>是则返回真</returns>
    private static bool IsTypeKeyedDictionaryField(FieldInfo field)
    {
        try
        {
            if (field.FieldType is null || field.FieldType.ContainsGenericParameters || !typeof(IDictionary).IsAssignableFrom(field.FieldType))
            {
                return false;
            }

            if (field.FieldType.IsGenericType)
            {
                return field.FieldType.GetGenericArguments()[0] == typeof(Type);
            }

            return true;
        }
        catch (TypeLoadException)
        {
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// 移除字典中键类型引用指定装载上下文的条目
    /// </summary>
    /// <param name="dictionary">待清理字典</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>移除条目数</returns>
    private static int RemoveTypeKeyedEntries(IDictionary dictionary, AssemblyLoadContext loadContext)
    {
        var ownedKeys = new List<object>();
        foreach (var key in dictionary.Keys)
        {
            if (key is Type type && TypeReferencesContext(type, loadContext))
            {
                ownedKeys.Add(key);
            }
        }

        foreach (var key in ownedKeys)
        {
            dictionary.Remove(key);
        }

        return ownedKeys.Count;
    }

    /// <summary>
    /// 判断字典是否引用指定装载上下文的类型
    /// </summary>
    /// <remarks>
    /// 枚举期间被并发修改、无法可靠判断时按可能引用处理，不漏报残留。
    /// </remarks>
    /// <param name="dictionary">待判断字典</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>可能引用装载上下文时返回真</returns>
    private static bool DictionaryReferencesContext(IDictionary dictionary, AssemblyLoadContext loadContext)
    {
        try
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                if (entry.Key is Type key && TypeReferencesContext(key, loadContext))
                {
                    return true;
                }

                if (entry.Value is Type value && TypeReferencesContext(value, loadContext))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            return true;
        }
    }

    /// <summary>
    /// 剔除属性助手缓存中插件条目
    /// </summary>
    /// <remarks>
    /// 一并剔除表达式编译缓存，无法清理时只告警，残留等宿主重启回收。
    /// 没有并发写保证的字典只登记失败，不做后台改写。
    /// </remarks>
    /// <param name="context">缓存剔除上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    internal static void EvictPropertyHelperCache(FurionCacheEvictionContext context, ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        var loadContext = context.LoadContext;
        try
        {
            var propertyHelperTypes = FindTypesByName(FurionCacheAnchorTargets.PropertyHelper);
            if (propertyHelperTypes.Count == 0)
            {
                context.ReportMissingTarget(FurionCacheAnchorTargets.PropertyHelper);
                logger?.LogWarning("The required MVC cache eviction target {TargetType} was not found; the removed plugin assembly may stay referenced until the process restarts.", FurionCacheAnchorTargets.PropertyHelper);
                return;
            }

            var removed = 0;
            var clearedAssemblies = new List<string>();
            foreach (var propertyHelperType in propertyHelperTypes)
            {
                var removedBefore = removed;
                foreach (var field in propertyHelperType.GetFields(StaticMembers))
                {
                    if (field.GetValue(null) is not { } value)
                    {
                        continue;
                    }

                    if (value is IDictionary dictionary)
                    {
                        if (!IsSafeForConcurrentMutation(dictionary))
                        {
                            if (DictionaryReferencesContext(dictionary, loadContext))
                            {
                                context.ReportFailure($"property helper dictionary {field.Name} is not thread-safe");
                            }

                            continue;
                        }

                        removed += RemoveTypeKeyedEntries(dictionary, loadContext);
                        continue;
                    }

                    removed += RemoveTypeKeyedConcurrentEntries(value, loadContext);
                }

                if (removed > removedBefore)
                {
                    clearedAssemblies.Add(propertyHelperType.Assembly.GetName().Name ?? "unknown");
                }
            }

            if (removed > 0)
            {
                logger?.LogInformation("Property helper cache eviction removed {Count} entry or entries from {Assemblies}.", removed, string.Join(", ", clearedAssemblies));
            }

            logger?.LogDebug("Property helper cache eviction inspected {CopyCount} type copy or copies.", propertyHelperTypes.Count);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure($"property helper cache eviction failed with {exception.GetType().Name}");
            logger?.LogWarning(exception, "Clearing the property helper cache failed; the removed plugin assembly may stay referenced until the process restarts.");
        }
    }

    /// <summary>
    /// 扫描静态字典中引用装载上下文的条目
    /// </summary>
    /// <remarks>
    /// 只读扫描，不改写缓存。
    /// 单次扫描有时间上限，到点返回已发现的部分并标记截断。
    /// </remarks>
    /// <param name="loadContext">待检查的装载上下文</param>
    /// <param name="budget">扫描时间上限</param>
    /// <param name="includeExpressionCaches">是否扫描逐模型表达式缓存</param>
    /// <returns>引用明细、无法检查的字典数与是否截断</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    internal static StaticCacheScanResult FindContextReferences(AssemblyLoadContext loadContext, TimeSpan budget,
        bool includeExpressionCaches)
    {
        ArgumentNullException.ThrowIfNull(loadContext);
        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, budget.TotalSeconds * Stopwatch.Frequency);
        var references = new List<StaticCacheReference>();
        var unverified = 0;
        var fields = GetStaticTypeKeyedDictionaryFields(null, out var discoveryTruncated, deadline);
        var truncated = discoveryTruncated;
        string? incompleteReason = null;
        foreach (var field in fields)
        {
            if (Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            var fieldName = (field.DeclaringType?.Assembly.GetName().Name ?? string.Empty) + "!" + (field.DeclaringType?.FullName ?? string.Empty) + "." + field.Name;
            try
            {
                if (field.GetValue(null) is not IDictionary dictionary || IsKnownEmptyDictionary(dictionary))
                {
                    continue;
                }

                var count = 0;
                var inspected = 0;
                foreach (DictionaryEntry entry in dictionary)
                {
                    if ((++inspected & 1023) == 0 && Stopwatch.GetTimestamp() >= deadline)
                    {
                        truncated = true;
                        break;
                    }

                    if (entry.Key is Type key && TypeReferencesContext(key, loadContext))
                    {
                        count++;
                        continue;
                    }

                    if (entry.Value is Type value && TypeReferencesContext(value, loadContext))
                    {
                        count++;
                    }
                }

                if (count > 0)
                {
                    references.Add(new StaticCacheReference(fieldName, count));
                }

                if (truncated)
                {
                    break;
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or TargetInvocationException)
            {
                unverified++;
            }
        }

        if (!truncated && includeExpressionCaches)
        {
            (truncated, incompleteReason) = FindExpressionCacheReferences(loadContext, deadline, references);
        }

        return new StaticCacheScanResult(references, unverified, truncated, incompleteReason);
    }

    /// <summary>
    /// 静态缓存里引用装载上下文的一处字段
    /// </summary>
    /// <param name="Field">字段全名</param>
    /// <param name="Count">命中条目数</param>
    internal readonly record struct StaticCacheReference(string Field, int Count);

    /// <summary>
    /// 静态缓存扫描结果
    /// </summary>
    /// <param name="References">确认引用装载上下文的字段</param>
    /// <param name="Unverified">无法安全检查的字典数量</param>
    /// <param name="Truncated">是否因时间上限提前结束</param>
    /// <param name="IncompleteReason">候选不完整的说明，完整时为空</param>
    internal sealed record StaticCacheScanResult(IReadOnlyList<StaticCacheReference> References, int Unverified, bool Truncated, string? IncompleteReason = null);
}
