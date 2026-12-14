// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Buffers;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 数组池残留探针的测试
/// </summary>
/// <remarks>
/// 探针只报告被卸载插件元素类型的池化数组。
/// 锚点清理之后必须报告干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionArrayPoolResidueProbeTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化数组池残留探针测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionArrayPoolResidueProbeTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证探针报告插件元素类型的池化数组
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_PooledPluginBuffers_ReportsLeak(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("array-pool-probe", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            SeedPool(pluginType);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = new FurionArrayPoolResidueProbe().Inspect("array-pool-probe",
                new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.ArrayPools);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains("Plugin.PluginDto");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证锚点清理后探针报告干净
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_AfterAnchorEvict_ReportsClean(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("array-pool-probe-clean", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            SeedPool(pluginType);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("array-pool-probe-clean", pluginAssembly, loadContext, services);

            new FurionArrayPoolCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = new FurionArrayPoolResidueProbe().Inspect("array-pool-probe-clean",
                new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(leak).IsNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证宿主注册了数组池残留探针
    /// </summary>
    [Test]
    public async Task Host_RegistersArrayPoolProbe()
    {
        using var app = TestHelpers.CreateApp();
        var sources = app.App.Services.GetServices<IFurionPluginResidueProbe>()
            .Select(static probe => probe.Source)
            .ToArray();

        await Assert.That(sources).Contains(FurionPluginResidueSources.ArrayPools);
    }

    /// <summary>
    /// 给元素类型的共享池放入池化数组
    /// </summary>
    /// <param name="elementType">元素类型</param>
    private static void SeedPool(Type elementType)
    {
        var closedPoolType = typeof(ArrayPool<>).MakeGenericType(elementType);
        var pool = closedPoolType.GetProperty("Shared", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var rent = closedPoolType.GetMethod("Rent", [typeof(int)])!;
        var returnArray = closedPoolType.GetMethod("Return", [elementType.MakeArrayType(), typeof(bool)])!;
        for (var index = 0; index < 5; index++)
        {
            _ = returnArray.Invoke(pool, [rent.Invoke(pool, [16]), false]);
        }
    }
}
