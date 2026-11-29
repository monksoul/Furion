// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 回收探测节流窗口的折叠计数测试
/// </summary>
/// <remarks>
/// 节流窗口内复用的探测结论没有执行 GC，折叠次数必须落成可观测计数。
/// </remarks>
public sealed class FurionUnloadCollectionProbeFoldTests
{
    /// <summary>
    /// 验证节流窗口内的探测被折叠并记录真实回收前的折叠次数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ThrottledProbe_IsFoldedAndExposed(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetProbeThrottle();
        _ = await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(10), cancellationToken: cancellationToken);
        await Assert.That(FurionPluginUnloadCollection.ProbeFoldedSinceLastRealProbe).IsEqualTo(0);

        _ = await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(10), cancellationToken: cancellationToken);
        await Assert.That(FurionPluginUnloadCollection.ProbeThrottledCount).IsEqualTo(1);
        await Assert.That(FurionPluginUnloadCollection.ProbeFoldedSinceLastRealProbe).IsEqualTo(1).Because("the throttled probe ran no GC and must be counted as folded");

        _ = await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(10), bypassThrottle: true, cancellationToken: cancellationToken);
        await Assert.That(FurionPluginUnloadCollection.LastThrottleWindowFolded).IsEqualTo(1).Because("the real collection exposes the folded count of the window it closed");
        await Assert.That(FurionPluginUnloadCollection.ProbeFoldedSinceLastRealProbe).IsEqualTo(0);
    }

    /// <summary>
    /// 验证复位节流时同时清空折叠计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResetProbeThrottle_ClearsFoldedCounters(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetProbeThrottle();
        _ = await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(10), cancellationToken: cancellationToken);
        _ = await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(10), cancellationToken: cancellationToken);

        FurionPluginUnloadCollection.ResetProbeThrottle();

        await Assert.That(FurionPluginUnloadCollection.ProbeFoldedSinceLastRealProbe).IsEqualTo(0);
        await Assert.That(FurionPluginUnloadCollection.LastThrottleWindowFolded).IsEqualTo(0);
    }
}
