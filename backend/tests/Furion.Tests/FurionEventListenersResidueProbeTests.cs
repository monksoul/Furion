// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Diagnostics.Tracing;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 事件监听器残留探针与锚点的测试
/// </summary>
/// <remarks>
/// 探针报告运行时事件监听器静态表里的插件监听器与事件源。
/// 锚点清理之后必须报告干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionEventListenersResidueProbeTests
{
    /// <summary>
    /// 插件程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化事件监听器残留探针测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionEventListenersResidueProbeTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证探针报告插件事件监听器且锚点清理后干净
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_PluginEventListener_ReportsLeak_AndAnchorClears(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("event-listeners-probe", isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var listenerType = assembly.GetType("Plugin.PinnedEventListener", throwOnError: true)!;
            var sourceType = assembly.GetType("Plugin.PinnedEventSource", throwOnError: true)!;
            var listener = (EventListener)Activator.CreateInstance(listenerType)!;
            var source = (EventSource)Activator.CreateInstance(sourceType)!;
            sourceType.GetMethod("WriteTick")!.Invoke(source, null);

            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("event-listeners-probe", assembly, loadContext, services);
            var probe = new FurionEventListenersResidueProbe();
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);

            var leak = probe.Inspect("event-listeners-probe", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.EventListeners);
            await Assert.That(leak.Detail).Contains("s_Listeners");

            new FurionEventListenerCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("event-listeners-probe", weakContext)).IsNull();
            GC.KeepAlive(listener);
            GC.KeepAlive(source);
        }
        finally
        {
            loadContext.Unload();
        }
    }
}
