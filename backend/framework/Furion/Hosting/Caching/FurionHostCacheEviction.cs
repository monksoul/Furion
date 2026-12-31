// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理宿主根容器实例缓存中归属插件的条目
/// </summary>
/// <remarks>
/// 只原地改写并发字典与已同步字典，其余字典只读。
/// 扫描根作用域单例的字段与有界对象图。
/// </remarks>
internal static class FurionHostCacheEviction
{
    /// <summary>
    /// 单次扫描的单例上限，2000
    /// </summary>
    internal const int MaxSingletons = 2000;

    /// <summary>
    /// 单次扫描的时间上限，200 毫秒
    /// </summary>
    internal static readonly TimeSpan DefaultBudget = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 各类型的实例字段，按弱键缓存
    /// </summary>
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> s_instanceFields = new();

    /// <summary>
    /// 剔除宿主根容器实例缓存中归属指定装载上下文的条目
    /// </summary>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="budget">扫描时间预算</param>
    /// <returns>剔除结果</returns>
    /// <exception cref="ArgumentNullException">服务提供器或装载上下文为空时抛出</exception>
    internal static HostCacheScanResult Evict(IServiceProvider services, AssemblyLoadContext loadContext, TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(loadContext);
        return Scan(services, loadContext, budget, mutate: true);
    }

    /// <summary>
    /// 只读扫描宿主根容器实例缓存中归属指定装载上下文的条目
    /// </summary>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="budget">扫描时间预算</param>
    /// <returns>扫描结果</returns>
    /// <exception cref="ArgumentNullException">服务提供器或装载上下文为空时抛出</exception>
    internal static HostCacheScanResult FindContextReferences(IServiceProvider services, AssemblyLoadContext loadContext, TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(loadContext);
        return Scan(services, loadContext, budget, mutate: false);
    }

    /// <summary>
    /// 只读扫描根单例非字典字段的字段图
    /// </summary>
    /// <remarks>
    /// 只报告，不改写宿主对象。
    /// </remarks>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="budget">扫描时间预算</param>
    /// <returns>持有源与扫描状态</returns>
    /// <exception cref="ArgumentNullException">服务提供器或装载上下文为空时抛出</exception>
    internal static HostCacheScanResult FindGraphReferences(
        IServiceProvider services,
        AssemblyLoadContext loadContext,
        TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(loadContext);
        var holders = new List<HostCacheReference>();
        var inspected = 0;
        var truncated = false;
        var retained = 0;
        var unverified = 0;
        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, budget.TotalSeconds * Stopwatch.Frequency);
        var singletons = new HashSet<object>(ReferenceEqualityComparer.Instance);
        CollectRootSingletons(services, singletons);
        foreach (var singleton in singletons)
        {
            if (inspected >= MaxSingletons || Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            inspected++;
            FieldInfo[] fields;
            try
            {
                fields = s_instanceFields.GetValue(singleton.GetType(), static type => GatherInstanceFields(type));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            foreach (var field in fields)
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    truncated = true;
                    break;
                }

                object? value;
                try
                {
                    value = field.GetValue(singleton);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    continue;
                }

                if (value is null or IDictionary)
                {
                    continue;
                }

                if (ReferencesContextGraph(value, loadContext, 3, out var graphIncomplete))
                {
                    retained++;
                    holders.Add(new HostCacheReference(
                        $"{singleton.GetType().Name}.{field.Name}",
                        1));
                    continue;
                }

                if (graphIncomplete)
                {
                    unverified++;
                    continue;
                }
            }

            if (truncated)
            {
                break;
            }
        }

        return new HostCacheScanResult(0, retained, holders, inspected, 0, truncated, unverified);
    }

    /// <summary>
    /// 扫描根作用域单例的字段并处理缓存条目
    /// </summary>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="budget">扫描时间预算</param>
    /// <param name="mutate">是否原地剔除并发字典里归属插件的条目</param>
    /// <returns>扫描结果</returns>
    private static HostCacheScanResult Scan(IServiceProvider services, AssemblyLoadContext loadContext, TimeSpan budget, bool mutate)
    {
        var holders = new List<HostCacheReference>();
        var removed = 0;
        var retained = 0;
        var dictionaries = 0;
        var inspected = 0;
        var truncated = false;
        var unverified = 0;
        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, budget.TotalSeconds * Stopwatch.Frequency);
        var singletons = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var seenDictionaries = new HashSet<IDictionary>(ReferenceEqualityComparer.Instance);
        CollectRootSingletons(services, singletons);

        foreach (var singleton in singletons)
        {
            if (inspected >= MaxSingletons || Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            inspected++;
            if (singleton is IDictionary ownDictionary && seenDictionaries.Add(ownDictionary))
            {
                dictionaries++;
                var outcome = InspectDictionary(ownDictionary, loadContext, mutate, deadline);
                removed += outcome.Removed;
                retained += outcome.Retained;
                unverified += outcome.Unverified ? 1 : 0;
                if (outcome.Retained > 0)
                {
                    holders.Add(new HostCacheReference(singleton.GetType().Name, outcome.Retained));
                }
            }

            FieldInfo[] fields;
            try
            {
                fields = s_instanceFields.GetValue(singleton.GetType(), static type => GatherInstanceFields(type));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            foreach (var field in fields)
            {
                object? value;
                try
                {
                    value = field.GetValue(singleton);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    continue;
                }

                if (value is not IDictionary dictionary)
                {
                    continue;
                }

                if (!seenDictionaries.Add(dictionary))
                {
                    continue;
                }

                dictionaries++;
                var outcome = InspectDictionary(dictionary, loadContext, mutate, deadline);
                removed += outcome.Removed;
                retained += outcome.Retained;
                unverified += outcome.Unverified ? 1 : 0;
                if (outcome.Retained > 0)
                {
                    holders.Add(new HostCacheReference(field.Name, outcome.Retained));
                }
            }
        }

        return new HostCacheScanResult(removed, retained, holders, inspected, dictionaries, truncated, unverified);
    }

    /// <summary>
    /// 收集根作用域里的单例对象
    /// </summary>
    /// <remarks>
    /// 根服务提供器的下一层字段里持有根作用域，作用域的已解析服务表与释放表就是单例来源。
    /// </remarks>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="singletons">单例集合</param>
    internal static void CollectRootSingletons(IServiceProvider services, HashSet<object> singletons)
    {
        foreach (var field in InstanceFields(services.GetType()))
        {
            object? scope;
            try
            {
                scope = field.GetValue(services);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            if (scope is null or string or Type || scope is Array || scope.GetType().IsPrimitive || scope.GetType().IsEnum)
            {
                continue;
            }

            foreach (var inner in InstanceFields(scope.GetType()))
            {
                object? value;
                try
                {
                    value = inner.GetValue(scope);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    continue;
                }

                try
                {
                    CollectCandidates(value, singletons);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                }
            }
        }
    }

    /// <summary>
    /// 收集容器里承载的对象
    /// </summary>
    /// <remarks>
    /// 字符串、类型与不含引用的数组跳过。
    /// 枚举期间集合变化只跳过该集合。
    /// </remarks>
    /// <param name="value">字段值</param>
    /// <param name="singletons">单例集合</param>
    private static void CollectCandidates(object? value, HashSet<object> singletons)
    {
        if (value is null or string or Type)
        {
            return;
        }

        switch (value)
        {
            case IDictionary dictionary:
                try
                {
                    foreach (DictionaryEntry entry in dictionary)
                    {
                        AddCandidate(entry.Value, singletons);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                }

                return;
            case Array array:
                if (array.GetType().GetElementType() is { } elementType
                    && (elementType.IsPrimitive || elementType.IsEnum || elementType == typeof(string)))
                {
                    return;
                }

                try
                {
                    foreach (var item in array)
                    {
                        AddCandidate(item, singletons);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                }

                return;
            case IEnumerable enumerable:
                try
                {
                    foreach (var item in enumerable)
                    {
                        AddCandidate(item, singletons);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                }

                return;
            default:
                return;
        }
    }

    /// <summary>
    /// 把一个候选对象加入单例集合
    /// </summary>
    /// <remarks>
    /// 字符串、类型、数组、原始类型与枚举直接跳过。
    /// </remarks>
    /// <param name="candidate">候选对象</param>
    /// <param name="singletons">单例集合</param>
    private static void AddCandidate(object? candidate, HashSet<object> singletons)
    {
        if (candidate is null or string or Type || candidate is Array
            || candidate.GetType().IsPrimitive || candidate.GetType().IsEnum)
        {
            return;
        }

        singletons.Add(candidate);
    }

    /// <summary>
    /// 读取类型继承链上的实例字段
    /// </summary>
    /// <param name="type">类型</param>
    /// <returns>实例字段数组，读取失败时为空数组</returns>
    private static FieldInfo[] InstanceFields(Type type)
    {
        try
        {
            return s_instanceFields.GetValue(type, static key => GatherInstanceFields(key));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>
    /// 检查单个字典并处理归属插件的条目
    /// </summary>
    /// <param name="dictionary">待检查字典</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="mutate">是否原地剔除</param>
    /// <param name="deadline">本次扫描的绝对截止时间戳</param>
    /// <returns>移除数、保留数与是否无法安全检查</returns>
    private static (int Removed, int Retained, bool Unverified) InspectDictionary(IDictionary dictionary, AssemblyLoadContext loadContext, bool mutate, long deadline)
    {
        var ownedKeys = new List<object>();
        var unverified = false;
        try
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    unverified = true;
                    break;
                }

                if (entry.Key is null)
                {
                    continue;
                }

                if (KeyReferencesContext(entry.Key, loadContext))
                {
                    ownedKeys.Add(entry.Key);
                    continue;
                }

                if (ReferencesContextGraph(entry.Value, loadContext, 2, out var graphIncomplete))
                {
                    ownedKeys.Add(entry.Key);
                }
                else if (graphIncomplete)
                {
                    unverified = true;
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (0, 0, true);
        }

        if (!mutate || ownedKeys.Count == 0 || !IsSafeForConcurrentMutation(dictionary))
        {
            return (0, ownedKeys.Count, unverified);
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
            }
        }

        return (removed, ownedKeys.Count - removed, unverified);
    }

    /// <summary>
    /// 宿主实例缓存一次扫描的结果
    /// </summary>
    /// <param name="Removed">已原地剔除的条目数</param>
    /// <param name="Retained">仍然引用装载上下文的条目数</param>
    /// <param name="Holders">仍持有插件条目的缓存字段</param>
    /// <param name="InspectedObjects">已扫描的单例数</param>
    /// <param name="InspectedDictionaries">已扫描的字典数</param>
    /// <param name="Truncated">是否因上界提前结束</param>
    /// <param name="Unverified">无法安全检查的字典或字段数量</param>
    internal readonly record struct HostCacheScanResult(
        int Removed,
        int Retained,
        IReadOnlyList<HostCacheReference> Holders,
        int InspectedObjects,
        int InspectedDictionaries,
        bool Truncated,
        int Unverified);

    /// <summary>
    /// 仍持有插件条目的一个宿主缓存字段
    /// </summary>
    /// <param name="Field">字段名</param>
    /// <param name="Count">引用条目数</param>
    internal readonly record struct HostCacheReference(string Field, int Count);
}
