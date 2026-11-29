// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;
using System.Collections;
using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 事件总线与在途请求在大数量级下的压力测试
/// </summary>
/// <remarks>
/// 与串行宿主资源用例共用一把锁，运行时独占宿主资源。
/// 规模与构建配置挂钩，Release 跑全量，Debug 跑缩小档，行为断言两种配置都执行。
/// 绝对耗时断言只在 Release 判定，Debug 只打印实际耗时。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionScaleBaselineTests
{
    /// <summary>
    /// 规模测试用的普通事件负载
    /// </summary>
    /// <remarks>
    /// 携带自增序号，衡量事件总线广播与发布的吞吐。
    /// </remarks>
    /// <param name="Value">事件序号</param>
    private sealed record ScaleEvent(int Value);

    /// <summary>
    /// 跨插件广播测试用的空事件负载
    /// </summary>
    /// <remarks>
    /// 不携带数据，衡量一万个插件同时订阅一次广播的扇出与清理。
    /// </remarks>
    private sealed record CrossPluginBroadcastEvent;

    /// <summary>
    /// 建一个干净的事件总线
    /// </summary>
    /// <returns>事件总线</returns>
    private static FurionEventBus CreateBus() => new(NullLogger<FurionEventBus>.Instance);

    /// <summary>
    /// 判断事件总线里是否还留着这个事件类型的订阅
    /// </summary>
    /// <param name="bus">事件总线</param>
    /// <param name="eventType">事件类型</param>
    /// <returns>是否仍留着</returns>
    private static async Task<bool> SubscriptionTableContains(FurionEventBus bus, Type eventType)
    {
        var field = typeof(FurionEventBus).GetField("_subscriptions", BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(field).IsNotNull();
        return ((IDictionary)field!.GetValue(bus)!).Contains(eventType);
    }

    /// <summary>
    /// 十万个订阅者收一次广播，再让一个订阅者连续收一百万次发布，全部到齐后清空订阅
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task EventBus_HundredThousandSubscribersAndMillionPublishes_Bounded(CancellationToken cancellationToken)
    {
        var subscriptions = TestHelpers.ScaleSize(100_000, 5_000);
        var publishes = TestHelpers.ScaleSize(1_000_000, 20_000);
        var bus = CreateBus();
        var delivered = 0;
        var stopwatch = Stopwatch.StartNew();
        for (var index = 0; index < subscriptions; index++)
        {
            bus.Subscribe<ScaleEvent>((_, _) => { Interlocked.Increment(ref delivered); return Task.CompletedTask; }, "scale-plugin");
        }

        await Assert.That(bus.SubscriptionCount(typeof(ScaleEvent))).IsEqualTo(subscriptions);

        await bus.PublishAsync(new ScaleEvent(1), cancellationToken);

        await Assert.That(Volatile.Read(ref delivered)).IsEqualTo(subscriptions);
        await bus.RemoveAllAsync("scale-plugin");
        await Assert.That(SubscriptionTableContains(bus, typeof(ScaleEvent))).IsFalse();

        var subscription = bus.Subscribe<ScaleEvent>((_, _) => { Interlocked.Increment(ref delivered); return Task.CompletedTask; }, "scale-plugin");
        for (var index = 0; index < publishes; index++)
        {
            await bus.PublishAsync(new ScaleEvent(index), cancellationToken);
        }

        await Assert.That(Volatile.Read(ref delivered)).IsEqualTo(subscriptions + publishes);
        subscription.Dispose();
        await bus.RemoveAllAsync("scale-plugin");
        await Assert.That(bus.SubscriptionCount()).IsEqualTo(0);
        await Assert.That(SubscriptionTableContains(bus, typeof(ScaleEvent))).IsFalse();
        TestHelpers.AssertWithinTimingBudget(stopwatch.Elapsed, TimeSpan.FromSeconds(180), "event bus scale run");
    }

    /// <summary>
    /// 十万个在途请求一次性全部取消，取消后计数为零且不报错
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task RequestTracker_HundredThousandRequests_CancelAllReturnsCountAndEmpties(CancellationToken cancellationToken)
    {
        var requests = TestHelpers.ScaleSize(100_000, 5_000);
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext();
        var handles = new FurionPluginRequestIdentity[requests];

        for (var index = 0; index < handles.Length; index++)
        {
            handles[index] = tracker.Register("scale-plugin", context);
        }

        await Assert.That(tracker.Count("scale-plugin")).IsEqualTo(requests);

        var canceled = tracker.CancelAll("scale-plugin");

        await Assert.That(canceled).IsEqualTo(requests);
        await Assert.That(tracker.Count("scale-plugin")).IsEqualTo(0);
        await Assert.That(tracker.CancelAll("scale-plugin")).IsEqualTo(0);
        await Assert.That(handles).All(handle => handle.Cancellation.IsCancellationRequested);
    }

    /// <summary>
    /// 一万个插件都订阅同一个事件，发布一次后每个插件都收到，再逐个退订，最后订阅全部清空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandPlugins_SubscribeBroadcast_FanOutToAllAndCleanupPerPlugin(CancellationToken cancellationToken)
        => await FurionScaleCoreRunner.RunOnceAsync("event-fanout", Core_TenThousandPlugins_SubscribeBroadcast_FanOutToAllAndCleanupPerPlugin, cancellationToken);

    /// <summary>
    /// 万级插件广播规模用例的共享执行主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    internal async Task Core_TenThousandPlugins_SubscribeBroadcast_FanOutToAllAndCleanupPerPlugin(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var count = TestHelpers.ScaleSize(10_000, 1_000);
        var delivered = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        var stopwatch = Stopwatch.StartNew();

        for (var index = 0; index < count; index++)
        {
            var pluginId = "comm-" + index.ToString("D6");
            bus.Subscribe<CrossPluginBroadcastEvent>((_, _) =>
            {
                delivered.AddOrUpdate(pluginId, 1, static (_, current) => current + 1);
                return Task.CompletedTask;
            }, pluginId);
        }

        await Assert.That(bus.SubscriptionCount(typeof(CrossPluginBroadcastEvent))).IsEqualTo(count);

        await bus.PublishAsync(new CrossPluginBroadcastEvent(), cancellationToken);

        await Assert.That(delivered).Count().IsEqualTo(count);
        await Assert.That(delivered.Values).All(value => value == 1);

        for (var index = 0; index < count; index++)
        {
            await bus.RemoveAllAsync("comm-" + index.ToString("D6"));
        }

        await Assert.That(bus.SubscriptionCount()).IsEqualTo(0);
        await Assert.That(SubscriptionTableContains(bus, typeof(CrossPluginBroadcastEvent))).IsFalse();
        TestHelpers.AssertWithinTimingBudget(stopwatch.Elapsed, TimeSpan.FromSeconds(120), $"inter-plugin broadcast at {count} plugins");
    }

    /// <summary>
    /// 一个源插件向一万个不同目标插件各发一条定向消息，每条只送达目标，逐个退订后订阅全清
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandTargetedPublishes_EachReachesOnlyItsTargetAndCleanupPerPlugin(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var count = TestHelpers.ScaleSize(10_000, 1_000);
        var delivered = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        var stopwatch = Stopwatch.StartNew();

        for (var index = 0; index < count; index++)
        {
            var targetId = "target-" + index.ToString("D6");
            bus.Subscribe<TargetedMessage>((message, _) =>
            {
                delivered.AddOrUpdate(message.Recipient, 1, static (_, current) => current + 1);
                return Task.CompletedTask;
            }, targetId);
        }

        await Assert.That(bus.SubscriptionCount(typeof(TargetedMessage))).IsEqualTo(count);

        for (var index = 0; index < count; index++)
        {
            var targetId = "target-" + index.ToString("D6");
            await bus.PublishToAsync(targetId, new TargetedMessage(targetId), cancellationToken);
        }

        await Assert.That(delivered).Count().IsEqualTo(count);
        await Assert.That(delivered.Values).All(value => value == 1);

        for (var index = 0; index < count; index++)
        {
            await bus.RemoveAllAsync("target-" + index.ToString("D6"));
        }

        await Assert.That(bus.SubscriptionCount()).IsEqualTo(0);
        await Assert.That(SubscriptionTableContains(bus, typeof(TargetedMessage))).IsFalse();
        TestHelpers.AssertWithinTimingBudget(stopwatch.Elapsed, TimeSpan.FromSeconds(120), $"targeted publishes at {count} plugins");
    }

    /// <summary>
    /// 定向投递测试用的消息负载
    /// </summary>
    /// <remarks>
    /// 携带目标插件标识，验证定向发布只送达目标插件。
    /// </remarks>
    /// <param name="Recipient">目标插件标识</param>
    private sealed record TargetedMessage(string Recipient);
}
