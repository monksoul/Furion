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
/// 登记表记下这件事，探针据此说明钉住来源。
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
        FurionSelfInitiatedRetirementRegistry.Record(pluginId);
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
            FurionSelfInitiatedRetirementRegistry.Remove(pluginId);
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
        FurionSelfInitiatedRetirementRegistry.Remove(pluginId);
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
        FurionSelfInitiatedRetirementRegistry.Record(pluginId);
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
            FurionSelfInitiatedRetirementRegistry.Remove(pluginId);
        }
    }

    /// <summary>
    /// 验证移除登记后探针不再报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_RemovedRegistration_ReportsNoLeak(CancellationToken cancellationToken)
    {
        const string pluginId = "self-retire.removed";
        var loadContext = new AssemblyLoadContext("self-retire-removed", isCollectible: true);
        FurionSelfInitiatedRetirementRegistry.Record(pluginId);
        FurionSelfInitiatedRetirementRegistry.Remove(pluginId);
        try
        {
            var probe = new FurionSelfInitiatedRetirementResidueProbe();
            var leak = probe.Inspect(pluginId, new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNull()
                .Because("Reinstall clears the registration so a stale restart cause is not reported.");
        }
        finally
        {
            loadContext.Unload();
        }
    }
}
