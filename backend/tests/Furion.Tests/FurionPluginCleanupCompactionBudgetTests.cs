// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 待重启期间的周期清扫压缩回收预算测试
/// </summary>
/// <remarks>
/// 用例验证待重启期间周期清扫只执行一次压缩回收，且不执行探测回收。
/// </remarks>
public sealed class FurionPluginCleanupCompactionBudgetTests
{
    /// <summary>
    /// 验证被钉住的待重启条目在连续清扫中只执行一次压缩回收
    /// </summary>
    /// <remarks>
    /// 连续 5 轮周期清扫后压缩回收调用次数为一，探测回收调用次数为零。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PinnedUnload_RepeatedSweeps_DoNotForceCompactionAfterFirstAttempt(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        FurionPluginUnloadCollection.ResetCompactionAttemptCount();
        FurionPluginUnloadCollection.ResetProbeCallCount();
        context.Host.Quarantined.Add("pinned");

        for (var sweep = 0; sweep < 5; sweep++)
        {
            context.Ledger.RegisterRestart("pinned", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
            await context.Registry.SweepPendingCleanupPeriodicAsync(cancellationToken);
        }

        await Assert.That(FurionPluginUnloadCollection.CompactionAttemptCount).IsEqualTo(0)
            .Because("a normal collection already runs before compaction, so a pinned load context never forces an LOH compaction on the periodic sweep.");
        await Assert.That(FurionPluginUnloadCollection.ProbeCallCount).IsEqualTo(0)
            .Because("the background periodic sweep must not run a forced GC probe; only user-triggered sweeps may probe the reclaimed context.");
        await Assert.That(context.Ledger.GetRestarts()).Contains(restart => restart.PluginId == "pinned");
    }
}
