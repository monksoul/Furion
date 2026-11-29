// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 万级容量矩阵，覆盖安装、卸载、升级、事件与通讯链路的可复跑证据
/// </summary>
/// <remarks>
/// 正式版把"万级"定义为容量目标，不承诺 1 万个真实 ALC 同时激活。
/// 本类把四条万级链路的权威用例串成容量矩阵，统一挂规模分类、统一超时与耗时预算，
/// 分别覆盖安装与卸载、升级、事件扇出、插件互调。容量类只保留耗时预算断言，归零断言在执行主体内。
/// 每个用例抽出的 internal 执行主体，供容量矩阵共用。
/// Release 规模一万，Debug 按各权威用例自身的缩小档执行。绝对耗时只在 Release 判定。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionPluginScaleCapacityTests
{
    /// <summary>
    /// 安装与卸载万级链路在容量预算内完成并归零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Capacity_TenThousandInstallAndUninstall_StaysWithinBudget(CancellationToken cancellationToken)
    {
        var elapsed = await FurionScaleCoreRunner.RunOnceAsync("install-uninstall",
            ct => new FurionPluginScaleLifecycleTests().Core_TenThousandPlugins_InstallDisableUninstall_PersistsLedgerAndZeroesEveryBucket(ct),
            cancellationToken);

        TestHelpers.AssertWithinTimingBudget(elapsed, TimeSpan.FromMinutes(10), "capacity install+uninstall");
        await Assert.That(FurionScaleCoreRunner.ExecutionCount("install-uninstall")).IsEqualTo(1)
            .Because("the capacity matrix must reuse the authoritative scale run instead of executing it twice in one process");
    }

    /// <summary>
    /// 升级万级链路在容量预算内完成并归零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Capacity_TenThousandUpgrade_StaysWithinBudget(CancellationToken cancellationToken)
    {
        var elapsed = await FurionScaleCoreRunner.RunOnceAsync("upgrade",
            ct => new FurionPluginScaleLifecycleTests().Core_TenThousandPlugins_UpgradeAllVersions_BumpAndUninstallZeroResidue(ct),
            cancellationToken);

        TestHelpers.AssertWithinTimingBudget(elapsed, TimeSpan.FromMinutes(10), "capacity upgrade");
        await Assert.That(FurionScaleCoreRunner.ExecutionCount("upgrade")).IsEqualTo(1);
    }

    /// <summary>
    /// 万级事件订阅与广播链路在容量预算内完成并逐插件清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Capacity_TenThousandEventFanOut_StaysWithinBudget(CancellationToken cancellationToken)
    {
        var elapsed = await FurionScaleCoreRunner.RunOnceAsync("event-fanout",
            ct => new FurionScaleBaselineTests().Core_TenThousandPlugins_SubscribeBroadcast_FanOutToAllAndCleanupPerPlugin(ct),
            cancellationToken);

        TestHelpers.AssertWithinTimingBudget(elapsed, TimeSpan.FromMinutes(10), "capacity event fan-out");
        await Assert.That(FurionScaleCoreRunner.ExecutionCount("event-fanout")).IsEqualTo(1);
    }

    /// <summary>
    /// 万次插件互调链路在容量预算内完成且无丢失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Capacity_TenThousandPluginCalls_StayWithinBudget(CancellationToken cancellationToken)
    {
        var elapsed = await FurionScaleCoreRunner.RunOnceAsync("plugin-calls",
            ct => new FurionPluginCallFlowTests().Core_Scale_TenThousandPluginHttpCalls_AllSucceedWithoutLoss(ct),
            cancellationToken);

        TestHelpers.AssertWithinTimingBudget(elapsed, TimeSpan.FromMinutes(5), "capacity plugin calls");
        await Assert.That(FurionScaleCoreRunner.ExecutionCount("plugin-calls")).IsEqualTo(1);
    }
}
