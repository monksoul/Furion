// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 看门狗观测事件的多宿主路由测试
/// </summary>
/// <remarks>
/// 超时、放弃与隔离事件可能来自没有异步上下文的线程。
/// 事件必须送到发起宿主的观测目标，而不是最后装配的宿主。
/// </remarks>
public sealed class FurionWatchdogObservationRoutingTests
{
    /// <summary>
    /// 验证无异步上下文时隔离事件到达发起宿主
    /// </summary>
    /// <remarks>
    /// 宿主 B 后装配，是进程级最近装配的目标。
    /// 在抑制异步上下文的线程上为宿主 A 发布事件，宿主 A 必须收到。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task QuarantineEvent_WithoutAmbientContext_ReachesOwningHostBus(CancellationToken cancellationToken)
    {
        using var hostA = TestHelpers.CreateApp();
        using var hostB = TestHelpers.CreateApp();
        var busA = hostA.App.Services.GetRequiredService<FurionEventBus>();
        var busB = hostB.App.Services.GetRequiredService<FurionEventBus>();
        var eventsA = new List<FurionPluginQuarantinedEvent>();
        var eventsB = new List<FurionPluginQuarantinedEvent>();
        using var subscriptionA = busA.Subscribe<FurionPluginQuarantinedEvent>((payload, _) =>
        {
            lock (eventsA)
            {
                eventsA.Add(payload);
            }

            return Task.CompletedTask;
        });
        using var subscriptionB = busB.Subscribe<FurionPluginQuarantinedEvent>((payload, _) =>
        {
            lock (eventsB)
            {
                eventsB.Add(payload);
            }

            return Task.CompletedTask;
        });

        ThreadPool.UnsafeQueueUserWorkItem(
            static _ => _ = FurionWatchdogObservation.QuarantinedAsync("routing-probe", "probe.quarantined", "probe"),
            null);

        await TestWait.WaitUntilAsync(
            () =>
            {
                lock (eventsA)
                {
                    return eventsA.Count == 1;
                }
            },
            TimeSpan.FromSeconds(10),
            cancellationToken);

        await Assert.That(eventsA).HasSingleItem(item => item.PluginId == "routing-probe" && item.ReasonCode == "probe.quarantined");
    }
}
