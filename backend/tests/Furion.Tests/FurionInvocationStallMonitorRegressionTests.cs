// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 同步段停滞监视的跨版本测试
/// </summary>
public sealed class FurionInvocationStallMonitorRegressionTests
{
    /// <summary>
    /// 验证最早进入的同步段离开后，其余滞留同步段仍被判为停滞
    /// </summary>
    [Test]
    public async Task EarliestLeave_KeepsLaterSyncSegmentTracked()
    {
        var timeProvider = new FakeTimeProvider();
        var pluginId = "stall-" + Guid.NewGuid().ToString("N");
        var monitor = typeof(FurionPluginIdentity).Assembly.GetType("Furion.Watchdog.FurionInvocationStallMonitor")!;
        var enter = monitor.GetMethod("Enter", BindingFlags.NonPublic | BindingFlags.Static)!;
        var leave = monitor.GetMethod("Leave", BindingFlags.NonPublic | BindingFlags.Static)!;
        var clear = monitor.GetMethod("Clear", BindingFlags.NonPublic | BindingFlags.Static)!;
        var tryGetStall = monitor.GetMethod("TryGetStall", BindingFlags.NonPublic | BindingFlags.Static)!;
        try
        {
            var firstToken = enter.Invoke(null, [pluginId, timeProvider.GetUtcNow()])!;
            timeProvider.Advance(TimeSpan.FromSeconds(2));
            var secondToken = enter.Invoke(null, [pluginId, timeProvider.GetUtcNow()])!;
            leave.Invoke(null, [pluginId, firstToken]);
            timeProvider.Advance(TimeSpan.FromSeconds(2));

            var arguments = new object?[] { pluginId, TimeSpan.FromSeconds(1), timeProvider, null };
            var stalled = (bool)tryGetStall.Invoke(null, arguments)!;

            await Assert.That(secondToken).IsNotEqualTo(firstToken);
            await Assert.That(stalled).IsTrue().Because("the later sync segment is still inside the handler and must stay tracked after the earliest leaves");
        }
        finally
        {
            clear.Invoke(null, [pluginId]);
        }
    }
}
