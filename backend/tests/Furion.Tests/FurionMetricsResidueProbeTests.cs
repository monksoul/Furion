// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Diagnostics.Metrics;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 指标仪表残留探针与锚点的测试
/// </summary>
/// <remarks>
/// 探针报告仪表观测回调里的插件方法。
/// 独占仪表由锚点释放，共享仪表保留并登记失败。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionMetricsResidueProbeTests
{
    /// <summary>
    /// 插件程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化指标仪表残留探针测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionMetricsResidueProbeTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证探针报告插件观测回调且独占仪表被锚点释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_PluginCallback_ReportsLeak_AndAnchorDisposesExclusiveMeter(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("metrics-probe-exclusive", isCollectible: true);
        Meter? meter = null;
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callback = (Func<int>)Delegate.CreateDelegate(
                typeof(Func<int>),
                assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!.GetMethod("Observe")!);
            meter = new Meter("furion-metrics-probe-exclusive-" + Guid.NewGuid().ToString("N"));
            _ = meter.CreateObservableGauge("plugin-gauge", callback);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("metrics-probe-exclusive", assembly, loadContext, services);
            var probe = new FurionMetricsResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);

            var leak = probe.Inspect("metrics-probe-exclusive", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.Metrics);
            await Assert.That(leak.Detail).Contains("plugin-gauge");

            new FurionMetricsCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("metrics-probe-exclusive", weakContext)).IsNull();
        }
        finally
        {
            meter?.Dispose();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证共享仪表保留插件回调时锚点登记失败且探针持续报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_SharedMeterWithPluginCallback_ReportsLeak_AndAnchorReportsFailure(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("metrics-probe-shared", isCollectible: true);
        Meter? meter = null;
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callback = (Func<int>)Delegate.CreateDelegate(
                typeof(Func<int>),
                assembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!.GetMethod("Observe")!);
            meter = new Meter("furion-metrics-probe-shared-" + Guid.NewGuid().ToString("N"));
            _ = meter.CreateObservableGauge("host-gauge", static () => 1);
            _ = meter.CreateObservableGauge("plugin-gauge", callback);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("metrics-probe-shared", assembly, loadContext, services);
            var probe = new FurionMetricsResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);

            var leak = probe.Inspect("metrics-probe-shared", weakContext);
            new FurionMetricsCacheAnchor().Evict(context);
            var after = probe.Inspect("metrics-probe-shared", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(context.Failures).IsNotEmpty();
            await Assert.That(after).IsNotNull();
            await Assert.That(after!.Detail).Contains("plugin-gauge");
        }
        finally
        {
            meter?.Dispose();
            loadContext.Unload();
        }
    }
}
