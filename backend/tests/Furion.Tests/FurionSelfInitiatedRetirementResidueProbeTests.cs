// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 自发起退役残留探针的测试
/// </summary>
/// <remarks>
/// 插件自己的端点处理升级或重载请求时，发起请求的栈帧钉住旧装载上下文。
/// 登记表按装载上下文记下这件事，探针据此说明钉住来源。
/// </remarks>
public sealed class FurionSelfInitiatedRetirementResidueProbeTests
{
    /// <summary>
    /// 验证登记后且装载上下文仍存活时报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_RecordedAndAlive_ReportsLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.recorded";
        var loadContext = new AssemblyLoadContext("self-retire-recorded", isCollectible: true);
        FurionSelfInitiatedRetirementRegistry.Record(pluginId, loadContext);
        try
        {
            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.SelfInitiatedRetirement);
            await Assert.That(leak.Recommendation).Contains("plugin itself", StringComparison.Ordinal);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证未登记时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_NotRecorded_ReportsNoLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.external";
        var loadContext = new AssemblyLoadContext("self-retire-external", isCollectible: true);
        try
        {
            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNull()
                .Because("An external retirement leaves no self-initiated registration, so the probe stays clean.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证装载上下文已回收时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ReclaimedContext_ReportsNoLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.reclaimed";
        var loadContext = new AssemblyLoadContext("self-retire-reclaimed", isCollectible: true);
        FurionSelfInitiatedRetirementRegistry.Record(pluginId, loadContext);
        try
        {
            var dead = new WeakReference<AssemblyLoadContext>(null!);
            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, dead);

            await Assert.That(leak).IsNull()
                .Because("The probe runs only while the load context is still alive.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证登记的是另一个装载上下文时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_OtherContext_ReportsNoLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.other";
        var recorded = new AssemblyLoadContext("self-retire-other-recorded", isCollectible: true);
        var inspected = new AssemblyLoadContext("self-retire-other-inspected", isCollectible: true);
        FurionSelfInitiatedRetirementRegistry.Record(pluginId, recorded);
        try
        {
            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, new WeakReference<AssemblyLoadContext>(inspected));

            await Assert.That(leak).IsNull()
                .Because("A new copy of the plugin keeps its own load context, so the earlier registration must not be reported against it.");
        }
        finally
        {
            recorded.Unload();
            inspected.Unload();
        }
    }

    /// <summary>
    /// 验证清除残留报告后探针仍报告自发起退役
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_AfterResidueReportCleared_ReportsLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.cleared";
        var loadContext = new AssemblyLoadContext("self-retire-cleared", isCollectible: true);
        FurionSelfInitiatedRetirementRegistry.Record(pluginId, loadContext);
        try
        {
            var eventBus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(eventBus);
            services.AddSingleton(sp => new FurionPluginResidueDiagnoser(
                sp,
                eventBus,
                sp.GetRequiredService<ILogger<FurionPluginResidueDiagnoser>>(),
                TimeProvider.System,
                TimeSpan.FromSeconds(1)));
            using var provider = services.BuildServiceProvider();
            provider.GetRequiredService<FurionPluginResidueDiagnoser>().Clear(pluginId);

            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull()
                .Because("Clearing a residue report must not clear the self-initiated retirement registration.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证装载上下文弱引用为空时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_NullContext_ReportsNoLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.null";
        var loadContext = new AssemblyLoadContext("self-retire-null", isCollectible: true);
        FurionSelfInitiatedRetirementRegistry.Record(pluginId, loadContext);
        try
        {
            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, null);

            await Assert.That(leak).IsNull()
                .Because("Without an unloaded load context the probe has nothing to attribute.");
        }
        finally
        {
            loadContext.Unload();
        }
    }
}
