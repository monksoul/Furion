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
/// 诊断监听器残留探针与锚点的测试
/// </summary>
/// <remarks>
/// 探针报告全局表与活动源实例列表里的插件监听器。
/// 锚点清理之后必须报告干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionDiagnosticsListenerResidueProbeTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化诊断监听器残留探针测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionDiagnosticsListenerResidueProbeTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证仪器订阅链中的插件监听器及锚点释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_MeterListenerWithEnabledInstrumentSubscription_ReportsLeak_AndAnchorDisposesIt(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("diagnostics-listener-subscription", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = pluginAssembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var method = callbacks.GetMethod("OnInstrumentPublished", BindingFlags.Public | BindingFlags.Static)!;
            var onPublished = (Action<Instrument, MeterListener>)Delegate.CreateDelegate(
                typeof(Action<Instrument, MeterListener>),
                method);
            using var meter = new Meter("furion-diagnostics-subscription-probe-" + Guid.NewGuid().ToString("N"));
            using var listener = new MeterListener { InstrumentPublished = onPublished };
            listener.Start();
            _ = meter.CreateCounter<int>("furion.diagnostics.subscription");
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext(
                "diagnostics-listener-subscription",
                pluginAssembly,
                loadContext,
                services);
            var probe = new FurionDiagnosticsListenerResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = probe.Inspect("diagnostics-listener-subscription", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Detail).Contains("Instrument._subscriptions");

            new FurionDiagnosticsListenerCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("diagnostics-listener-subscription", weakContext)).IsNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证派生仪表上的仪器订阅仍能报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_MeterListenerWithDerivedMeter_ReportsLeak_AndAnchorDisposesIt(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("diagnostics-listener-derived-meter", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = pluginAssembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var method = callbacks.GetMethod("OnInstrumentPublished", BindingFlags.Public | BindingFlags.Static)!;
            var onPublished = (Action<Instrument, MeterListener>)Delegate.CreateDelegate(
                typeof(Action<Instrument, MeterListener>),
                method);
            using var meter = new DerivedMeter("furion-diagnostics-derived-probe-" + Guid.NewGuid().ToString("N"));
            using var listener = new MeterListener { InstrumentPublished = onPublished };
            listener.Start();
            _ = meter.CreateCounter<int>("furion.diagnostics.derived.subscription");
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext(
                "diagnostics-listener-derived-meter",
                pluginAssembly,
                loadContext,
                services);
            var probe = new FurionDiagnosticsListenerResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = probe.Inspect("diagnostics-listener-derived-meter", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Detail).Contains("Instrument._subscriptions");
            await Assert.That(leak.Detail).DoesNotContain("scan incomplete");

            new FurionDiagnosticsListenerCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("diagnostics-listener-derived-meter", weakContext)).IsNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证探针报告全局表与活动源列表里的插件监听器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_PluginListener_ReportsLeak_AndAnchorRemovesIt(CancellationToken cancellationToken)
    {
        _ = typeof(MeterListener);
        var loadContext = new AssemblyLoadContext("diagnostics-listener-probe", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var listener = CreatePluginListener(pluginAssembly);
            var source = new ActivitySource("furion-diagnostics-probe-" + Guid.NewGuid().ToString("N"));
            ActivitySource.AddActivityListener(listener);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("diagnostics-listener-probe", pluginAssembly, loadContext, services);
            var probe = new FurionDiagnosticsListenerResidueProbe();
            cancellationToken.ThrowIfCancellationRequested();

            var leak = probe.Inspect("diagnostics-listener-probe", new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.DiagnosticsListeners);
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(1);
            await Assert.That(leak.Detail).Contains("ActivitySource");

            new FurionDiagnosticsListenerCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("diagnostics-listener-probe",
                new WeakReference<AssemblyLoadContext>(loadContext))).IsNull();
            _ = source;
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证诊断监听器订阅的探针与锚点清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_DiagnosticListenerAllListenersSubscription_ReportsLeak_AndAnchorRemovesIt(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("diagnostic-listener-all", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var callbacks = pluginAssembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
            var method = callbacks.GetMethod("OnDiagnosticListener", BindingFlags.Public | BindingFlags.Static)!;
            var onNext = (Action<DiagnosticListener>)Delegate.CreateDelegate(typeof(Action<DiagnosticListener>), method);
            var observer = new CallbackObserver<DiagnosticListener>(onNext);
            var subscription = DiagnosticListener.AllListeners.Subscribe(observer);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext(
                "diagnostic-listener-all",
                pluginAssembly,
                loadContext,
                services);
            var probe = new FurionDiagnosticsListenerResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = probe.Inspect("diagnostic-listener-all", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Detail).Contains("DiagnosticListener.AllListeners");

            new FurionDiagnosticsListenerCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("diagnostic-listener-all", weakContext)).IsNull();
            subscription.Dispose();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证宿主注册了诊断监听器残留探针
    /// </summary>
    [Test]
    public async Task Host_RegistersDiagnosticsListenerProbe()
    {
        using var app = TestHelpers.CreateApp();
        var sources = app.App.Services.GetServices<IFurionPluginResidueProbe>()
            .Select(static probe => probe.Source)
            .ToArray();

        await Assert.That(sources).Contains(FurionPluginResidueSources.DiagnosticsListeners);
    }

    /// <summary>
    /// 用插件程序集里的回调创建监听器
    /// </summary>
    /// <param name="pluginAssembly">插件程序集</param>
    /// <returns>回调指向插件程序集的监听器</returns>
    private static ActivityListener CreatePluginListener(Assembly pluginAssembly)
    {
        var callbacks = pluginAssembly.GetType("Plugin.PluginCallbacks", throwOnError: true)!;
        var method = callbacks.GetMethod("ShouldListenTo",
            BindingFlags.Public | BindingFlags.Static)!;
        var shouldListen = (Func<ActivitySource, bool>)Delegate.CreateDelegate(typeof(Func<ActivitySource, bool>), method);

        return new ActivityListener
        {
            ShouldListenTo = shouldListen,
            Sample = static (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllData
        };
    }

    /// <summary>
    /// 把下一个值转发给回调的观察者
    /// </summary>
    /// <typeparam name="T">值类型</typeparam>
    /// <param name="onNext">收到值时调用的回调</param>
    private sealed class CallbackObserver<T>(Action<T> onNext) : IObserver<T>
    {
        /// <inheritdoc />
        public void OnCompleted()
        {
        }

        /// <inheritdoc />
        public void OnError(Exception error)
        {
        }

        /// <inheritdoc />
        public void OnNext(T value) => onNext(value);
    }

    /// <summary>
    /// 计量仪表的派生类型
    /// </summary>
    /// <param name="name">仪表名</param>
    private sealed class DerivedMeter(string name) : Meter(name);
}
