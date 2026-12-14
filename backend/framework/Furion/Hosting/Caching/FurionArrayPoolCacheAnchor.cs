// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理数组池中归属被卸载插件的缓冲数组
/// </summary>
/// <remarks>
/// 只清被卸载插件的元素类型对应的池，宿主与其他插件的池不变。
/// 分桶字段取不到时记为缺失目标，程序集可能保留到进程重启。
/// </remarks>
internal sealed class FurionArrayPoolCacheAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 数组池分桶数组的字段名
    /// </summary>
    private const string BucketsFieldName = "_buckets";

    /// <summary>
    /// 分桶对象里分区数组的字段名
    /// </summary>
    private const string PartitionsFieldName = "_partitions";

    /// <summary>
    /// 分区里缓冲数组的字段名
    /// </summary>
    private const string ArraysFieldName = "_arrays";

    /// <summary>
    /// 线程本地分桶表的字段名
    /// </summary>
    private const string ThreadLocalBucketsFieldName = "_allTlsBuckets";

    /// <summary>
    /// 线程本地槽位里缓冲数组的字段名
    /// </summary>
    private const string ThreadLocalSlotArrayFieldName = "Array";

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var inspectedPools = 0;
        var clearedPools = 0;
        var clearedBuckets = 0;
        var clearedBuffers = 0;
        foreach (var type in EnumeratePluginTypes(context.LoadContext))
        {
            Type closedPoolType;
            try
            {
                closedPoolType = typeof(ArrayPool<>).MakeGenericType(type);
            }
            catch (Exception exception) when (exception is ArgumentException or TypeLoadException or NotSupportedException or InvalidOperationException)
            {
                continue;
            }

            object? pool;
            try
            {
                pool = ReadSharedPool(closedPoolType);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"array pool {closedPoolType.FullName} could not be read: {exception.GetType().Name}");
                continue;
            }

            if (pool is null)
            {
                continue;
            }

            inspectedPools++;
            try
            {
                var buckets = FindBuckets(pool);
                if (buckets is null)
                {
                    context.ReportMissingTarget(pool.GetType().FullName ?? pool.GetType().Name);
                    continue;
                }

                var count = buckets.Length;
                Array.Clear(buckets, 0, count);
                clearedPools++;
                clearedBuckets += count;
                clearedBuffers += ClearThreadLocalBuffers(pool);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"array pool {pool.GetType().FullName} could not be cleared: {exception.GetType().Name}");
            }
        }

        logger?.LogDebug(
            "Array pool eviction of plugin {PluginId} inspected {InspectedPools} pool or pools, cleared {ClearedPools} pool or pools, {ClearedBuckets} bucket or buckets and {ClearedBuffers} thread-local buffer or buffers.",
            context.PluginId,
            inspectedPools,
            clearedPools,
            clearedBuckets,
            clearedBuffers);
    }

    /// <summary>
    /// 扫描数组池里归属指定装载上下文的缓冲数组
    /// </summary>
    /// <remarks>
    /// 只读扫描，不清空缓冲数组。
    /// 单次扫描有时间上限，到点停止并标记截断。
    /// </remarks>
    /// <param name="loadContext">待检查的装载上下文</param>
    /// <param name="budget">扫描时间上限</param>
    /// <returns>按元素类型统计的引用明细与是否截断</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    internal static PoolScanResult FindContextReferences(AssemblyLoadContext loadContext, TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(loadContext);
        var references = new List<PoolReference>();
        var truncated = false;
        var deadline = Stopwatch.GetTimestamp() + (long)Math.Max(1, budget.TotalSeconds * Stopwatch.Frequency);
        foreach (var type in EnumeratePluginTypes(loadContext))
        {
            if (Stopwatch.GetTimestamp() >= deadline)
            {
                truncated = true;
                break;
            }

            Type closedPoolType;
            try
            {
                closedPoolType = typeof(ArrayPool<>).MakeGenericType(type);
            }
            catch (Exception exception) when (exception is ArgumentException or TypeLoadException or NotSupportedException or InvalidOperationException)
            {
                continue;
            }

            object? pool;
            try
            {
                pool = ReadSharedPool(closedPoolType);
            }
            catch (Exception)
            {
                continue;
            }

            if (pool is null)
            {
                continue;
            }

            var count = CountSharedBuffers(pool) + CountThreadLocalBuffers(pool);
            if (count > 0)
            {
                references.Add(new PoolReference(type.FullName ?? type.Name, count));
            }
        }

        return new PoolScanResult(references, truncated);
    }

    /// <summary>
    /// 读取闭合泛型数组池类型持有的共享池实例
    /// </summary>
    /// <param name="closedPoolType">闭合泛型数组池类型</param>
    /// <returns>共享池实例，找不到时为空</returns>
    private static object? ReadSharedPool(Type closedPoolType)
    {
        foreach (var field in closedPoolType.GetFields(StaticMembers))
        {
            if (field.GetValue(null) is { } value && closedPoolType.IsInstanceOfType(value))
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>
    /// 取池实例的分桶数组
    /// </summary>
    /// <remarks>
    /// 分桶字段在池实现类型或基类上，字段值必须是一维数组。
    /// </remarks>
    /// <param name="pool">池实例</param>
    /// <returns>分桶数组，取不到时为空</returns>
    private static Array? FindBuckets(object pool)
    {
        var field = FindInstanceField(pool.GetType(), BucketsFieldName);
        return field?.GetValue(pool) is Array { Rank: 1 } buckets ? buckets : null;
    }

    /// <summary>
    /// 统计共享分桶里仍保留的缓冲数组
    /// </summary>
    /// <param name="pool">池实例</param>
    /// <returns>缓冲数组数量</returns>
    private static int CountSharedBuffers(object pool)
    {
        if (FindBuckets(pool) is not { } buckets)
        {
            return 0;
        }

        var count = 0;
        for (var index = 0; index < buckets.Length; index++)
        {
            if (buckets.GetValue(index) is not { } partitions
                || FindInstanceField(partitions.GetType(), PartitionsFieldName)?.GetValue(partitions) is not Array partitionArray)
            {
                continue;
            }

            for (var slot = 0; slot < partitionArray.Length; slot++)
            {
                if (partitionArray.GetValue(slot) is { } partition
                    && FindInstanceField(partition.GetType(), ArraysFieldName)?.GetValue(partition) is Array buffers)
                {
                    count += CountNonNullElements(buffers);
                }
            }
        }

        return count;
    }

    /// <summary>
    /// 统计线程本地分桶里仍保留的缓冲数组
    /// </summary>
    /// <param name="pool">池实例</param>
    /// <returns>缓冲数组数量</returns>
    private static int CountThreadLocalBuffers(object pool)
    {
        var count = 0;
        foreach (var slots in EnumerateThreadLocalBuckets(pool))
        {
            count += CountThreadLocalSlots(slots);
        }

        return count;
    }

    /// <summary>
    /// 清空线程本地分桶里的缓冲数组
    /// </summary>
    /// <param name="pool">池实例</param>
    /// <returns>清掉的缓冲数组数量</returns>
    private static int ClearThreadLocalBuffers(object pool)
    {
        var cleared = 0;
        foreach (var slots in EnumerateThreadLocalBuckets(pool))
        {
            cleared += CountThreadLocalSlots(slots);
            Array.Clear(slots, 0, slots.Length);
        }

        return cleared;
    }

    /// <summary>
    /// 枚举池实例登记的线程本地分桶表
    /// </summary>
    /// <param name="pool">池实例</param>
    /// <returns>线程本地槽位数组序列</returns>
    private static IEnumerable<Array> EnumerateThreadLocalBuckets(object pool)
    {
        var field = FindInstanceField(pool.GetType(), ThreadLocalBucketsFieldName);
        if (field?.GetValue(pool) is not IEnumerable entries)
        {
            yield break;
        }

        foreach (var entry in entries)
        {
            Array? slots = null;
            try
            {
                slots = entry?.GetType().GetProperty("Key", InstanceMembers)?.GetValue(entry) as Array;
            }
            catch (Exception)
            {
            }

            if (slots is not null)
            {
                yield return slots;
            }
        }
    }

    /// <summary>
    /// 统计数组里非空的缓冲数组
    /// </summary>
    /// <param name="buffers">缓冲数组集合</param>
    /// <returns>非空缓冲数组数量</returns>
    private static int CountNonNullElements(Array buffers)
    {
        var count = 0;
        for (var index = 0; index < buffers.Length; index++)
        {
            if (buffers.GetValue(index) is not null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 统计线程本地槽位持有的缓冲数组
    /// </summary>
    /// <remarks>
    /// 槽位结构体的 <c>Array</c> 字段为空表示该槽位没有缓冲数组。
    /// </remarks>
    /// <param name="slots">槽位数组</param>
    /// <returns>非空缓冲数组数量</returns>
    private static int CountThreadLocalSlots(Array slots)
    {
        var arrayField = slots.GetType().GetElementType()?.GetField(ThreadLocalSlotArrayFieldName, InstanceMembers);
        if (arrayField is null)
        {
            return 0;
        }

        var count = 0;
        for (var index = 0; index < slots.Length; index++)
        {
            if (slots.GetValue(index) is { } slot && arrayField.GetValue(slot) is not null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 按名称查找实例字段
    /// </summary>
    /// <param name="type">字段持有者类型</param>
    /// <param name="name">字段名</param>
    /// <returns>字段，找不到时为空</returns>
    private static FieldInfo? FindInstanceField(Type type, string name)
    {
        var current = type;
        while (current is not null && current != typeof(object))
        {
            if (current.GetField(name, InstanceMembers) is { } field)
            {
                return field;
            }

            current = current.BaseType;
        }

        return null;
    }

    /// <summary>
    /// 枚举插件装载上下文里的类型
    /// </summary>
    /// <remarks>
    /// 跳过开放泛型与含泛型形参的类型。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>类型序列</returns>
    private static IEnumerable<Type> EnumeratePluginTypes(AssemblyLoadContext loadContext)
    {
        foreach (var assembly in loadContext.Assemblies)
        {
            foreach (var type in GetAccessibleTypes(assembly))
            {
                if (type.IsGenericTypeDefinition || type.ContainsGenericParameters)
                {
                    continue;
                }

                yield return type;
            }
        }
    }

    /// <summary>
    /// 数组池里仍保留缓冲数组的一处元素类型
    /// </summary>
    /// <param name="ElementType">元素类型全名</param>
    /// <param name="Count">仍保留的缓冲数组数量</param>
    internal readonly record struct PoolReference(string ElementType, int Count);

    /// <summary>
    /// 数组池扫描结果
    /// </summary>
    /// <param name="References">仍保留缓冲数组的元素类型</param>
    /// <param name="Truncated">是否因时间上限提前结束</param>
    internal sealed record PoolScanResult(IReadOnlyList<PoolReference> References, bool Truncated);
}
