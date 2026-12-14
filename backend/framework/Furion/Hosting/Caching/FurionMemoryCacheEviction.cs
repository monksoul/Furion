// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Microsoft.Extensions.Caching.Memory;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理宿主内存缓存中归属插件的条目
/// </summary>
/// <remarks>
/// 键或值引用插件类型或插件实例时命中。
/// 值最多检查两层对象，遍历未完成时记为失败。
/// </remarks>
internal static class FurionMemoryCacheEviction
{
    /// <summary>
    /// 单次扫描的默认时间上限，500 毫秒
    /// </summary>
    internal static readonly TimeSpan DefaultBudget = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// 扫描根容器可见的宿主内存缓存
    /// </summary>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="budget">单次扫描时间上限</param>
    /// <param name="mutate">是否删除归属插件的条目</param>
    /// <returns>扫描与删除结果</returns>
    /// <exception cref="ArgumentNullException">服务提供器或装载上下文为空时抛出</exception>
    internal static MemoryCacheScanResult Scan(
        IServiceProvider services,
        AssemblyLoadContext loadContext,
        TimeSpan budget,
        bool mutate)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(loadContext);

        var caches = CollectCaches(services, out var failures);
        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, budget.TotalSeconds * Stopwatch.Frequency);
        var references = new List<MemoryCacheReference>();
        var removed = 0;
        var truncated = false;
        foreach (var cache in caches)
        {
            if (Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            try
            {
                foreach (var key in cache.Keys)
                {
                    if (Stopwatch.GetTimestamp() >= deadline)
                    {
                        truncated = true;
                        break;
                    }

                    if (key is null || !cache.TryGetValue(key, out var value))
                    {
                        continue;
                    }

                    var keyOwned = KeyReferencesContext(key, loadContext);
                    var valueOwned = false;
                    var incomplete = false;
                    if (!keyOwned)
                    {
                        valueOwned = ReferencesContextGraph(value, loadContext, 2, out incomplete);
                    }

                    if (incomplete)
                    {
                        failures++;
                        continue;
                    }

                    if (!keyOwned && !valueOwned)
                    {
                        continue;
                    }

                    references.Add(new MemoryCacheReference(
                        DescribeType(cache),
                        DescribeObject(key),
                        DescribeObject(value),
                        keyOwned,
                        valueOwned));
                    if (!mutate)
                    {
                        continue;
                    }

                    try
                    {
                        cache.Remove(key);
                        removed++;
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        failures++;
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures++;
            }

            if (truncated)
            {
                break;
            }
        }

        return new MemoryCacheScanResult(caches.Count, references.Count, removed, references, failures, truncated);
    }

    /// <summary>
    /// 收集根容器单例与直接字段持有的宿主内存缓存
    /// </summary>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="failures">无法检查的自定义缓存或读取失败次数</param>
    /// <returns>去重后的内存缓存实例清单</returns>
    private static List<MemoryCache> CollectCaches(IServiceProvider services, out int failures)
    {
        failures = 0;
        var caches = new List<MemoryCache>();
        var seen = new HashSet<MemoryCache>(ReferenceEqualityComparer.Instance);
        var singletons = new HashSet<object>(ReferenceEqualityComparer.Instance);
        FurionHostCacheEviction.CollectRootSingletons(services, singletons);
        foreach (var singleton in singletons)
        {
            AddCache(singleton, caches, seen);
            FieldInfo[] fields;
            try
            {
                fields = GatherInstanceFields(singleton.GetType());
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

                AddCache(value, caches, seen);
            }
        }

        try
        {
            var memoryCache = services.GetService(typeof(IMemoryCache));
            if (memoryCache is MemoryCache builtIn)
            {
                AddCache(builtIn, caches, seen);
            }
            else if (memoryCache is not null)
            {
                failures++;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            failures++;
        }

        return caches;
    }

    /// <summary>
    /// 把一个宿主缓存实例加入去重清单
    /// </summary>
    /// <param name="value">候选对象</param>
    /// <param name="caches">缓存清单</param>
    /// <param name="seen">已见缓存集合</param>
    private static void AddCache(object? value, List<MemoryCache> caches, HashSet<MemoryCache> seen)
    {
        if (value is MemoryCache cache && seen.Add(cache))
        {
            caches.Add(cache);
        }
    }

    /// <summary>
    /// 读取对象的安全诊断名称
    /// </summary>
    /// <remarks>
    /// 不调用插件代码，不输出字符串键内容。
    /// </remarks>
    /// <param name="value">待描述对象</param>
    /// <returns>只含类型名、程序集名或字符串长度的说明</returns>
    private static string DescribeObject(object? value) => value switch
    {
        null => "null",
        Type type => "Type:" + (type.FullName ?? type.Name),
        Assembly assembly => "Assembly:" + (assembly.GetName().Name ?? string.Empty),
        string text => "string(" + text.Length + ")",
        _ => DescribeType(value)
    };

    /// <summary>
    /// 读取对象运行时类型的安全名称
    /// </summary>
    /// <param name="value">待描述对象</param>
    /// <returns>类型全名或短名</returns>
    private static string DescribeType(object value)
    {
        var type = value.GetType();
        return type.FullName ?? type.Name;
    }

    /// <summary>
    /// 一次内存缓存扫描的结果
    /// </summary>
    /// <param name="Caches">发现的宿主内存缓存数</param>
    /// <param name="Retained">命中归属条目的数量</param>
    /// <param name="Removed">已删除的条目数</param>
    /// <param name="References">命中条目的安全描述</param>
    /// <param name="Failures">无法检查的缓存或删除失败次数</param>
    /// <param name="Truncated">是否因时间上限提前结束</param>
    internal readonly record struct MemoryCacheScanResult(
        int Caches,
        int Retained,
        int Removed,
        IReadOnlyList<MemoryCacheReference> References,
        int Failures,
        bool Truncated);

    /// <summary>
    /// 一处仍归属插件的内存缓存条目
    /// </summary>
    /// <param name="Cache">缓存类型全名</param>
    /// <param name="Key">键的安全描述</param>
    /// <param name="Value">值的安全描述</param>
    /// <param name="KeyOwned">是否由插件键命中</param>
    /// <param name="ValueOwned">是否由插件值命中</param>
    internal readonly record struct MemoryCacheReference(
        string Cache,
        string Key,
        string Value,
        bool KeyOwned,
        bool ValueOwned);
}
