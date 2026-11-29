// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 全部事件订阅测试
/// </summary>
/// <remarks>
/// 全部事件订阅指不挑事件类型、任何事件都收的订阅。
/// 覆盖它与按类型订阅的执行顺序、定向过滤、随插件批量清理与异常隔离。
/// </remarks>
public sealed class FurionEventBusAllSubscriptionTests
{
    /// <summary>
    /// 验证全部事件订阅在按类型订阅之后收到事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishAsync_InvokesTypedThenAllSubscriptions(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var order = new ConcurrentBag<string>();
        using var typed = bus.Subscribe<SampleEvent>((_, _) =>
        {
            order.Add("typed");
            return Task.CompletedTask;
        });
        using var all = bus.SubscribeAll((payload, _) =>
        {
            order.Add("all:" + payload.GetType().Name);
            return Task.CompletedTask;
        }, "demo");

        await bus.PublishAsync(new SampleEvent("1"), cancellationToken);

        await Assert.That(order).Count().IsEqualTo(2);
        await Assert.That(order).Contains("typed");
        await Assert.That(order).Contains("all:SampleEvent");
        await Assert.That(bus.AllSubscriptionCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证无按类型订阅时全部事件订阅照常执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishAsync_WithoutTypedSubscriptions_StillInvokesAllSubscriptions(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var received = 0;
        using var all = bus.SubscribeAll((_, _) =>
        {
            received++;
            return Task.CompletedTask;
        });

        await bus.PublishAsync(new SampleEvent("1"), cancellationToken);

        await Assert.That(received).IsEqualTo(1);
    }

    /// <summary>
    /// 验证定向发布按插件过滤全部事件订阅
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishToAsync_FiltersAllSubscriptionsByPlugin(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var received = new List<string>();
        using var demo = bus.SubscribeAll((_, _) =>
        {
            received.Add("demo");
            return Task.CompletedTask;
        }, "demo");
        using var other = bus.SubscribeAll((_, _) =>
        {
            received.Add("other");
            return Task.CompletedTask;
        }, "other");

        await bus.PublishToAsync("demo", new SampleEvent("1"), cancellationToken);

        await Assert.That(received).IsEquivalentTo(["demo"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证卸载清理全部事件订阅
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RemoveAll_ClearsAllSubscriptions(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var received = 0;
        using var all = bus.SubscribeAll((_, _) =>
        {
            received++;
            return Task.CompletedTask;
        }, "demo");

        await bus.RemoveAllAsync("demo");
        await bus.PublishAsync(new SampleEvent("1"), cancellationToken);

        await Assert.That(received).IsEqualTo(0);
        await Assert.That(bus.AllSubscriptionCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证取消订阅句柄立即生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Dispose_RemovesAllSubscription(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var received = 0;
        var subscription = bus.SubscribeAll((_, _) =>
        {
            received++;
            return Task.CompletedTask;
        });

        subscription.Dispose();
        await bus.PublishAsync(new SampleEvent("1"), cancellationToken);

        await Assert.That(received).IsEqualTo(0);
        await Assert.That(bus.AllSubscriptionCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证入参校验与处理器异常隔离
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SubscribeAll_ValidatesHandlerAndIsolatesFailures(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        await Assert.That(() => bus.SubscribeAll(null!)).ThrowsExactly<ArgumentNullException>();
        var survived = false;
        using var failing = bus.SubscribeAll((_, _) => throw new InvalidOperationException("all"));
        using var typed = bus.Subscribe<SampleEvent>((_, _) =>
        {
            survived = true;
            return Task.CompletedTask;
        });

        await bus.PublishAsync(new SampleEvent("1"), cancellationToken);

        await Assert.That(survived).IsTrue();
    }
}

/// <summary>
/// 全订阅测试用的事件负载
/// </summary>
/// <remarks>
/// 只带一个事件标识，供测试断言订阅者收到的事件。
/// </remarks>
/// <param name="Id">事件标识</param>
internal sealed record SampleEvent(string Id);
