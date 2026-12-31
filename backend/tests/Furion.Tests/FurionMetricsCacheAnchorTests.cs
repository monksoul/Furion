// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Runtime;
using System.Collections;
using System.Diagnostics.Metrics;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 指标仪表缓存锚点的驱逐范围测试
/// </summary>
/// <remarks>
/// 锚点只释放观测回调属于被卸载装载上下文的仪表。
/// 属主的仪表必须从进程级仪表表里消失，不属主的仪表必须留在表里，否则会误伤宿主与其他插件。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionMetricsCacheAnchorTests
{
    /// <summary>
    /// 插件程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化指标仪表缓存锚点测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionMetricsCacheAnchorTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证回调属于目标程序集的仪表被释放
    /// </summary>
    [Test]
    public async Task Evict_DisposesMetersOwnedByTheTargetAssembly()
    {
        var assembly = typeof(FurionMetricsCacheAnchorTests).Assembly;
        var loadContext = AssemblyLoadContext.GetLoadContext(assembly)!;
        using var services = new ServiceCollection().BuildServiceProvider();
        var meter = new Meter("furion-metrics-anchor-owned-" + Guid.NewGuid().ToString("N"));
        _ = meter.CreateObservableCounter("owned", static () => 1);
        var context = new FurionCacheEvictionContext("metrics-anchor-owned", assembly, loadContext, services);

        new FurionMetricsCacheAnchor().Evict(context);

        await Assert.That(IsRegistered(meter)).IsFalse().Because("The meter owned by the unloaded context is still registered in the process-wide meter list.");
        meter.Dispose();
    }

    /// <summary>
    /// 验证回调不属于目标程序集的仪表不会被释放
    /// </summary>
    [Test]
    public async Task Evict_KeepsMetersOwnedByAnotherAssembly()
    {
        var loadContext = new AssemblyLoadContext("metrics-anchor-foreign", isCollectible: true);
        var meter = new Meter("furion-metrics-anchor-foreign-" + Guid.NewGuid().ToString("N"));
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            using var services = new ServiceCollection().BuildServiceProvider();
            _ = meter.CreateObservableCounter("foreign", static () => 1);
            var context = new FurionCacheEvictionContext("metrics-anchor-foreign", pluginAssembly, loadContext, services);

            new FurionMetricsCacheAnchor().Evict(context);

            await Assert.That(IsRegistered(meter)).IsTrue().Because("The meter that belongs to another assembly was disposed by the anchor.");
        }
        finally
        {
            meter.Dispose();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证仪表释放抛错时计入锚点失败
    /// </summary>
    [Test]
    public async Task Evict_MeterDisposeThrows_ReportsFailure()
    {
        var loader = new CollectiblePluginContext();
        var meter = new ThrowingMeter("furion-metrics-anchor-throwing-" + Guid.NewGuid().ToString("N"));
        try
        {
            var assembly = loader.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var observe = (Func<int>)Delegate.CreateDelegate(
                typeof(Func<int>), callbacks.GetMethod("Observe", BindingFlags.Public | BindingFlags.Static)!);
            _ = meter.CreateObservableCounter("throwing", observe);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("metrics-anchor-throwing", assembly, loader, services);

            new FurionMetricsCacheAnchor().Evict(context);

            await Assert.That(context.Failures.Count).IsEqualTo(1);
            await Assert.That(context.Failures[0]).Contains("disposing meter");
        }
        finally
        {
            meter.Dispose();
            loader.Unload();
        }
    }

    /// <summary>
    /// 判断仪表是否仍在进程级仪表表里
    /// </summary>
    /// <param name="meter">指标仪表</param>
    /// <returns>仍在表里返回真</returns>
    private static async Task<bool> IsRegistered(Meter meter)
    {
        var field = typeof(Meter).GetField("s_allMeters", BindingFlags.Static | BindingFlags.NonPublic);
        await Assert.That(field).IsNotNull();
        var meters = field!.GetValue(null) as IEnumerable;
        await Assert.That(meters).IsNotNull();
        foreach (var candidate in meters!)
        {
            if (ReferenceEquals(candidate, meter))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 首次释放抛异常的计量仪表
    /// </summary>
    /// <param name="name">仪表名</param>
    private sealed class ThrowingMeter(string name) : Meter(name)
    {
        /// <summary>
        /// 是否已抛过异常
        /// </summary>
        private bool _thrown;

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (!_thrown)
            {
                _thrown = true;
                throw new InvalidOperationException("meter dispose failed");
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 可回收的测试装载上下文
    /// </summary>
    private sealed class CollectiblePluginContext : AssemblyLoadContext
    {
        /// <summary>
        /// 创建可回收装载上下文
        /// </summary>
        public CollectiblePluginContext()
            : base("plugin-metrics-anchor-test-" + Guid.NewGuid().ToString("N"), isCollectible: true)
        {
        }

        /// <inheritdoc />
        protected override Assembly? Load(AssemblyName assemblyName) => null;

        /// <inheritdoc />
        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;
    }
}
