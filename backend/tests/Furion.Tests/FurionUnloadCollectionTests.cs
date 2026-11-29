// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 普通回收最小间隔节流的测试
/// </summary>
/// <remarks>
/// 普通完整回收是进程级阻塞动作，每个插件卸载最多探测两次。
/// 两次探测落在同一秒内时，后一次复用前一次的结论。
/// 首次探测没有上次结论，必须真执行一次回收。
/// </remarks>
public sealed class FurionUnloadCollectionTests
{
    /// <summary>
    /// 验证最小间隔内的重复探测复用上次结论且计入节流次数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CollectForProbe_RepeatedWithinInterval_ReusesLastConclusion(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetProbeCallCount();
        FurionPluginUnloadCollection.ResetProbeThrottle();

        var first = await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken);
        var second = await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken);

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(FurionPluginUnloadCollection.ProbeCallCount).IsEqualTo(2);
        await Assert.That(FurionPluginUnloadCollection.ProbeThrottledCount).IsEqualTo(1)
            .Because("The second probe fell inside the one-second interval and must reuse the previous conclusion.");
    }

    /// <summary>
    /// 验证强制探测忽略最小间隔立即重新回收
    /// </summary>
    /// <remarks>
    /// 升级回滚决策每次都重新探测旧副本。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CollectForProbe_BypassThrottle_CollectsAgain(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetProbeCallCount();
        FurionPluginUnloadCollection.ResetProbeThrottle();

        await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken);
        await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(5), bypassThrottle: true, cancellationToken);

        await Assert.That(FurionPluginUnloadCollection.ProbeCallCount).IsEqualTo(2);
        await Assert.That(FurionPluginUnloadCollection.ProbeThrottledCount).IsEqualTo(0)
            .Because("A forced probe must collect even inside the one-second interval.");
    }

    /// <summary>
    /// 验证间隔过后的探测重新执行回收而不复用旧结论
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CollectForProbe_AfterInterval_CollectsAgain(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetProbeCallCount();
        FurionPluginUnloadCollection.ResetProbeThrottle();

        await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken);
        FurionPluginUnloadCollection.ExpireProbeThrottleForTest();
        await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken);

        await Assert.That(FurionPluginUnloadCollection.ProbeCallCount).IsEqualTo(2);
        await Assert.That(FurionPluginUnloadCollection.ProbeThrottledCount).IsEqualTo(0)
            .Because("A probe after the one-second interval is not throttled.");
    }
}
