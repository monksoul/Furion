// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 进程级跟踪监听器锚点与探针的测试
/// </summary>
/// <remarks>
/// 锚点只摘插件监听器，宿主监听器保持不变。
/// 探针在锚点清理前报残留，清理后报干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionTraceListenerCacheAnchorTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化跟踪监听器锚点测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionTraceListenerCacheAnchorTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证锚点摘掉插件监听器并保留宿主监听器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_RemovesPluginTraceListener_AndKeepsHostListener(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("trace-listener-anchor", isCollectible: true);
        var hostListener = new HostTraceListener();
        Trace.Listeners.Add(hostListener);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginListener = CreatePluginListener(pluginAssembly);
            Trace.Listeners.Add(pluginListener);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(Trace.Listeners.Contains(pluginListener)).IsTrue();
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("trace-listener-anchor", pluginAssembly, loadContext, services);

            new FurionTraceListenerCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();
            await Assert.That(Trace.Listeners.Contains(pluginListener)).IsFalse()
                .Because("the listener of the unloaded plugin must leave the process-wide collection");
            await Assert.That(Trace.Listeners.Contains(hostListener)).IsTrue()
                .Because("a host listener must stay in the process-wide collection");
        }
        finally
        {
            Trace.Listeners.Remove(hostListener);
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证插件没有注册监听器时锚点与探针都不报残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_WithoutPluginTraceListener_ReportsNothing(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("trace-listener-empty", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            cancellationToken.ThrowIfCancellationRequested();

            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("trace-listener-empty", pluginAssembly, loadContext, services);
            new FurionTraceListenerCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();

            var outcome = new FurionTraceListenerResidueProbe()
                .InspectOutcome("trace-listener-empty", new WeakReference<AssemblyLoadContext>(loadContext));
            await Assert.That(outcome.Status).IsEqualTo(FurionPluginResidueProbeStatus.Clean);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证探针在锚点清理前报残留、清理后报干净
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ReportsPluginTraceListener_UntilAnchorRemovesIt(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("trace-listener-probe", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginListener = CreatePluginListener(pluginAssembly);
            Trace.Listeners.Add(pluginListener);
            cancellationToken.ThrowIfCancellationRequested();

            var reference = new WeakReference<AssemblyLoadContext>(loadContext);
            var leak = new FurionTraceListenerResidueProbe().Inspect("trace-listener-probe", reference);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.TraceListeners);
            await Assert.That(leak.RetainedCount).IsEqualTo(1);
            await Assert.That(leak.Detail).Contains("PinnedTraceListener");

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionTraceListenerCacheAnchor()
                .Evict(new FurionCacheEvictionContext("trace-listener-probe", pluginAssembly, loadContext, services));
            cancellationToken.ThrowIfCancellationRequested();

            var outcome = new FurionTraceListenerResidueProbe().InspectOutcome("trace-listener-probe", reference);
            await Assert.That(outcome.Status).IsEqualTo(FurionPluginResidueProbeStatus.Clean);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 在插件程序集里创建跟踪监听器实例
    /// </summary>
    /// <param name="pluginAssembly">插件程序集</param>
    /// <returns>插件跟踪监听器</returns>
    private static TraceListener CreatePluginListener(Assembly pluginAssembly)
    {
        var listenerType = pluginAssembly.GetType("Plugin.PinnedTraceListener", throwOnError: true)!;
        return (TraceListener)Activator.CreateInstance(listenerType)!;
    }

    /// <summary>
    /// 宿主侧跟踪监听器
    /// </summary>
    private sealed class HostTraceListener : TraceListener
    {
        /// <inheritdoc />
        public override void Write(string? message)
        {
        }

        /// <inheritdoc />
        public override void WriteLine(string? message)
        {
        }
    }
}
