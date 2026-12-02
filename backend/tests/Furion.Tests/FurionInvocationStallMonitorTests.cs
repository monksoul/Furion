// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 端点同步段停滞监视测试
/// </summary>
/// <remarks>
/// 处理器在首个 await 之前的同步段无法被取消，只能靠滞留时长判定。
/// 并发请求退出时不得清掉别人挂住的现场。
/// 最早进入者离开不得漏检其余滞留请求。
/// </remarks>
public sealed class FurionInvocationStallMonitorTests
{
    /// <summary>
    /// 验证一次未到限时的扫描不会让同一在飞请求永久漏检
    /// </summary>
    [Test]
    public async Task RepeatedProbe_BeforeTimeout_StillDetectsStallLater()
    {
        var timeProvider = new FakeTimeProvider();
        var pluginId = "stall-" + Guid.NewGuid().ToString("N");
        try
        {
            _ = FurionInvocationStallMonitor.Enter(pluginId, timeProvider.GetUtcNow());
            timeProvider.Advance(TimeSpan.FromMilliseconds(200));
            await Assert.That(FurionInvocationStallMonitor.TryGetStall(pluginId, TimeSpan.FromSeconds(1), timeProvider, out _)).IsFalse();

            timeProvider.Advance(TimeSpan.FromSeconds(2));
            await Assert.That(FurionInvocationStallMonitor.TryGetStall(pluginId, TimeSpan.FromSeconds(1), timeProvider, out var stalledFor)).IsTrue()
                .Because("a request that is still inside the synchronous section must stay detectable after an earlier below-limit scan.");
            await Assert.That(stalledFor).IsGreaterThan(TimeSpan.FromSeconds(1));
        }
        finally
        {
            FurionInvocationStallMonitor.Clear(pluginId);
        }
    }

    /// <summary>
    /// 验证并发请求退出不会清除被挂住请求的停滞标记
    /// </summary>
    [Test]
    public async Task ConcurrentLeave_DoesNotClearStalledRequest()
    {
        var timeProvider = new FakeTimeProvider();
        var pluginId = "stall-" + Guid.NewGuid().ToString("N");
        try
        {
            var stalledToken = FurionInvocationStallMonitor.Enter(pluginId, timeProvider.GetUtcNow());
            var concurrentToken = FurionInvocationStallMonitor.Enter(pluginId, timeProvider.GetUtcNow());
            FurionInvocationStallMonitor.Leave(pluginId, concurrentToken);
            timeProvider.Advance(TimeSpan.FromSeconds(10));

            var stalled = FurionInvocationStallMonitor.TryGetStall(pluginId, TimeSpan.FromSeconds(1), timeProvider, out var stalledFor);

            await Assert.That(stalledToken).IsGreaterThan(0);
            await Assert.That(concurrentToken).IsNotEqualTo(stalledToken);
            await Assert.That(stalled).IsTrue();
            await Assert.That(stalledFor).IsGreaterThan(TimeSpan.FromSeconds(1));
        }
        finally
        {
            FurionInvocationStallMonitor.Clear(pluginId);
        }
    }
}
