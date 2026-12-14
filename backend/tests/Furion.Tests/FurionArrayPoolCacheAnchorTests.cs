// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Runtime;
using System.Buffers;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 数组池缓存锚点的测试
/// </summary>
/// <remarks>
/// 锚点只清被卸载插件元素类型对应的池。
/// 宿主元素类型的池保持不变。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionArrayPoolCacheAnchorTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化数组池缓存锚点测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionArrayPoolCacheAnchorTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证锚点清空插件元素类型的池并保留宿主元素类型的池
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_ClearsPluginElementPool_AndKeepsHostElementPool(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("array-pool-anchor", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var pluginPool = SeedPoolPartitions(pluginType);
            var hostPool = SeedPoolPartitions(typeof(HostPayload));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(CountBuckets(pluginPool)).IsGreaterThan(0)
                .Because("the plugin pool must hold a bucket partition before eviction");
            await Assert.That(CountBuckets(hostPool)).IsGreaterThan(0)
                .Because("the host pool must hold a bucket partition before eviction");
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("array-pool-anchor", pluginAssembly, loadContext, services);

            new FurionArrayPoolCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();
            await Assert.That(CountBuckets(pluginPool)).IsEqualTo(0)
                .Because("the pool of the unloaded plugin element type must drop its pooled arrays");
            await Assert.That(CountBuckets(hostPool)).IsGreaterThan(0)
                .Because("the pool of a host element type must keep its pooled arrays");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证插件没有池化数组时锚点不报失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_PluginWithoutPooledArrays_ReportsNothing(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("array-pool-empty", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("array-pool-empty", pluginAssembly, loadContext, services);

            new FurionArrayPoolCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 给元素类型的共享池放入池化数组与分桶分区
    /// </summary>
    /// <param name="elementType">元素类型</param>
    /// <returns>共享池实例</returns>
    private static object SeedPoolPartitions(Type elementType)
    {
        var closedPoolType = typeof(ArrayPool<>).MakeGenericType(elementType);
        var pool = closedPoolType.GetProperty("Shared", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var rent = closedPoolType.GetMethod("Rent", [typeof(int)])!;
        var returnArray = closedPoolType.GetMethod("Return", [elementType.MakeArrayType(), typeof(bool)])!;
        for (var index = 0; index < 5; index++)
        {
            _ = returnArray.Invoke(pool, [rent.Invoke(pool, [16]), false]);
        }

        var buckets = (Array?)FindInstanceField(pool.GetType(), "_buckets")!.GetValue(pool);
        var partitionsType = buckets!.GetType().GetElementType()!;
        buckets.SetValue(Activator.CreateInstance(partitionsType, nonPublic: true), 0);
        return pool;
    }

    /// <summary>
    /// 统计池的分桶数组里非空的分区数
    /// </summary>
    /// <param name="pool">共享池实例</param>
    /// <returns>非空分区数，取不到分桶字段时返回 -1</returns>
    private static int CountBuckets(object pool)
    {
        var field = FindInstanceField(pool.GetType(), "_buckets");
        if (field?.GetValue(pool) is not Array buckets)
        {
            return -1;
        }

        var count = 0;
        for (var index = 0; index < buckets.Length; index++)
        {
            if (buckets.GetValue(index) is not null)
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
            if (current.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } field)
            {
                return field;
            }

            current = current.BaseType;
        }

        return null;
    }

    /// <summary>
    /// 池化测试用宿主载荷类型
    /// </summary>
    public sealed class HostPayload
    {
        /// <summary>
        /// 序号
        /// </summary>
        public int Index { get; set; }
    }
}
