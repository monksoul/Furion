// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 看门狗超时记录全局预算逐出的测试
/// </summary>
/// <remarks>
/// 全局预算满后新插件超时不再被静默拒收，而是逐出全局最旧记录后写入。
/// 每次逐出都递增逐出计数。
/// </remarks>
public sealed class FurionWatchdogStoreEvictionTests
{
    /// <summary>
    /// 验证全局预算满时新插件记录经逐出最旧后写入，最旧分桶被逐出
    /// </summary>
    [Test]
    public async Task Store_GlobalBudgetFull_EvictsOldestAcrossBuckets()
    {
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { PerPluginRecordLimit = 2, GlobalRecordLimit = 2 });
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        store.RecordTimeout(Timeout("alpha", "startup", t0));
        store.RecordTimeout(Timeout("beta", "startup", t0.AddMinutes(1)));
        await Assert.That(store.EvictedTimeouts).IsEqualTo(0);

        store.RecordTimeout(Timeout("gamma", "startup", t0.AddMinutes(2)));

        await Assert.That(store.Total).IsEqualTo(2);
        await Assert.That(store.EvictedTimeouts).IsEqualTo(1);
        await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "alpha"))).IsEmpty();
        await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "beta"))).HasSingleItem();
        await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "gamma"))).HasSingleItem();
    }

    /// <summary>
    /// 验证逐出新桶最旧后写入并保持全局总数有界
    /// </summary>
    [Test]
    public async Task Store_NewBuckets_KeepGlobalTotalBounded()
    {
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { PerPluginRecordLimit = 1, GlobalRecordLimit = 1 });
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        for (var index = 0; index < 3; index++)
        {
            store.RecordTimeout(Timeout($"plugin-{index}", "startup", t0.AddMinutes(index)));
        }

        await Assert.That(store.Total).IsEqualTo(1);
        await Assert.That(store.EvictedTimeouts).IsEqualTo(2);
        await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "plugin-0"))).IsEmpty();
        await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "plugin-1"))).IsEmpty();
        await Assert.That((await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "plugin-2"))).HasSingleItem())!.Phase).IsEqualTo("startup");
    }

    /// <summary>
    /// 验证单分组环形逐出同样计入逐出计数
    /// </summary>
    [Test]
    public async Task Store_PerPluginRingEviction_CountsEvicted()
    {
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { PerPluginRecordLimit = 1, GlobalRecordLimit = 8 });
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        store.RecordTimeout(Timeout("demo", "startup", t0));
        store.RecordTimeout(Timeout("demo", "shutdown", t0.AddMinutes(1)));

        await Assert.That(store.Total).IsEqualTo(1);
        await Assert.That(store.EvictedTimeouts).IsEqualTo(1);
        await Assert.That((await Assert.That(store.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: "demo"))).HasSingleItem())!.Phase).IsEqualTo("shutdown");
    }

    /// <summary>
    /// 构造超时记录
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">阶段名</param>
    /// <param name="timestampUtc">记录时间戳</param>
    /// <returns>超时记录</returns>
    private static FurionWatchdogTimeoutRecord Timeout(string pluginId, string phase, DateTimeOffset timestampUtc) => new(pluginId, phase, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), FurionWatchdogDisposition.Abandoned, true, timestampUtc);
}
