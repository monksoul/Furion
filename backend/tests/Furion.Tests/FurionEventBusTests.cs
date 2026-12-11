// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;
using Furion.Plugins.Registry.Events;
using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 事件总线测试
/// </summary>
/// <remarks>
/// 事件总线是插件之间收发事件的中转站。
/// 覆盖广播与定向投递、超时放弃、异常隔离、退订与清理。
/// 处理器执行有超时上限，超时按投递失败计数。
/// </remarks>
public sealed class FurionEventBusTests
{
    /// <summary>
    /// 构建事件总线
    /// </summary>
    /// <returns>事件总线</returns>
    private static FurionEventBus CreateBus() => new(NullLogger<FurionEventBus>.Instance);

    /// <summary>
    /// 验证处理器失败记录归因发布方并标出接收方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_HandlerFailure_ObservationRecordKeepsPublisherAndTarget(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer(100);
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, eventBuffer: buffer);
        using var subscription = bus.Subscribe<ObservationEvent>((_, _) => throw new InvalidOperationException("handler failed"), "target-plugin");

        await bus.PublishAsync(new ObservationEvent(), cancellationToken);

        var page = buffer.Query(null, null, LogLevel.Error, 1, 10);
        var failure = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(failure.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(failure.TargetPluginId).IsEqualTo("target-plugin");
    }

    /// <summary>
    /// 验证生命周期事件按目标插件过滤，同时保留发布者为大脑
    /// </summary>
    /// <remarks>
    /// 注册中心事件由大脑发布、指向被操作的插件，按插件过滤必须能命中目标插件。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Query_PluginFilter_MatchesLifecycleTarget(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer(100);
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, eventBuffer: buffer);

        await bus.PublishAsync(new FurionPluginActivatedEvent("demo-target"), cancellationToken);

        var record = (await Assert.That(buffer.Query("demo-target", null, null, 1, 10).Items).HasSingleItem())!;
        await Assert.That(record.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(record.TargetPluginId).IsEqualTo("demo-target");
        await Assert.That(buffer.Query(FurionDefaults.BrainId, null, null, 1, 10).Items).Count().IsEqualTo(1);
    }

    /// <summary>
    /// 验证处理器内递归发布同一事件被发布深度守卫拒绝
    /// </summary>
    /// <remarks>
    /// 越界后其他事件仍可正常发布。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_HandlerRepublishesSameEvent_IsRejectedByDepthGuard(CancellationToken cancellationToken)
    {
        var options = new FurionEventOptions { MaxPublishDepth = 4 };
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, options: options);
        var caught = new TaskCompletionSource<FurionEventException>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = bus.Subscribe<RecursivePublishEvent>(async (payload, token) =>
        {
            try
            {
                await bus.PublishAsync(payload, token);
            }
            catch (FurionEventException exception)
            {
                caught.TrySetResult(exception);
            }
        });
        var stopwatch = Stopwatch.StartNew();

        await bus.PublishAsync(new RecursivePublishEvent(), cancellationToken);
        var exception = await caught.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);

        await Assert.That(exception.Code).IsEqualTo(FurionEventException.PublishDepthExceededCode);
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(2));

        var otherDelivered = 0;
        using var other = bus.Subscribe<AfterDepthEvent>((_, _) =>
        {
            Interlocked.Increment(ref otherDelivered);
            return Task.CompletedTask;
        });
        await bus.PublishAsync(new AfterDepthEvent(), cancellationToken);
        await Assert.That(otherDelivered).IsEqualTo(1);
    }

    /// <summary>
    /// 递归发布测试事件
    /// </summary>
    private sealed record RecursivePublishEvent;

    /// <summary>
    /// 深度守卫之后的普通事件
    /// </summary>
    private sealed record AfterDepthEvent;

    /// <summary>
    /// 观测记录测试事件
    /// </summary>
    private sealed record ObservationEvent;

    /// <summary>
    /// 验证空处理器抛出参数空异常
    /// </summary>
    [Test]
    public async Task Subscribe_NullHandler_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => CreateBus().Subscribe<string>(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("handler");
    }

    /// <summary>
    /// 验证广播发布送达全部订阅者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_Broadcast_InvokesAllHandlers(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new ConcurrentBag<string>();
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add("a:" + payload); });
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add("b:" + payload); });

        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(received).Count().IsEqualTo(2);
        await Assert.That(received).Contains("a:hello");
        await Assert.That(received).Contains("b:hello");
    }

    /// <summary>
    /// 验证无序广播并行投递，慢订阅者之间互不延迟
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_Broadcast_DeliversHandlersConcurrently(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        using var bothEntered = new CountdownEvent(2);
        var overlapped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task HandleAsync()
        {
            bothEntered.Signal();
            if (bothEntered.Wait(s_concurrencyWindow))
            {
                overlapped.TrySetResult();
            }

            return Task.CompletedTask;
        }

        bus.Subscribe<string>((_, _) => HandleAsync());
        bus.Subscribe<string>((_, _) => HandleAsync());

        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(overlapped.Task).IsCompleted().Because("Broadcast handlers were not delivered concurrently.");
    }

    /// <summary>
    /// 验证无序广播遵守同时执行上限且不丢投递
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_Broadcast_RespectsMaxConcurrentHandlers(CancellationToken cancellationToken)
    {
        var options = new FurionEventOptions { MaxConcurrentHandlers = 2 };
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, options: options);
        var active = 0;
        var peak = 0;
        var delivered = 0;

        for (var index = 0; index < 8; index++)
        {
            bus.Subscribe<string>(async (_, token) =>
            {
                var now = Interlocked.Increment(ref active);
                Interlocked.Increment(ref delivered);
                var observedPeak = Volatile.Read(ref peak);
                while (now > observedPeak)
                {
                    var previousPeak = Interlocked.CompareExchange(ref peak, now, observedPeak);
                    if (previousPeak == observedPeak)
                    {
                        break;
                    }

                    observedPeak = previousPeak;
                }

                await Task.Delay(20, token);
                Interlocked.Decrement(ref active);
            }, "p1");
        }

        await bus.PublishAsync("hello", cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(delivered).IsEqualTo(8);
        await Assert.That(peak).IsBetween(1, 2);
    }

    /// <summary>
    /// 验证挂死处理器只让发布方等待一轮处理器限时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_Broadcast_HangingHandlers_WaitsAtMostOneRound(CancellationToken cancellationToken)
    {
        var options = new FurionEventOptions
        {
            MaxConcurrentHandlers = 2,
            HandlerTimeout = TimeSpan.FromMilliseconds(300)
        };
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, options: options);
        using var entered = new CountdownEvent(2);
        for (var index = 0; index < 2; index++)
        {
            bus.Subscribe<string>(async (_, _) =>
            {
                entered.Signal();
                await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None).ConfigureAwait(false);
            });
        }

        var stopwatch = Stopwatch.StartNew();
        await bus.PublishAsync("hello", cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        stopwatch.Stop();

        await Assert.That(entered.CurrentCount).IsEqualTo(0);
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(5))
            .Because("The publisher must wait at most one round of the handler timeout.");
    }

    /// <summary>
    /// 并发重叠判定窗口
    /// </summary>
    /// <remarks>
    /// 两个处理器同时在场才放行，窗口上限 5 秒。
    /// </remarks>
    private static readonly TimeSpan s_concurrencyWindow = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 验证定向发布只送达目标插件订阅
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishTo_Targeted_InvokesOnlyMatchingPluginHandlers(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new List<string>();
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add(payload); }, "p1");
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add(payload); }, "p2");

        await bus.PublishToAsync("p1", "hello", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["hello"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证无订阅者时发布为无害空操作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_NoSubscribers_DoesNothing(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        await bus.PublishAsync("hello", cancellationToken);

        var statistics = bus.GetDeliveryStatistics();
        await Assert.That(statistics.Handlers).IsEqualTo(0);
        await Assert.That(statistics.Published).IsEqualTo(1);
        await Assert.That(statistics.Delivered).IsEqualTo(0);
    }

    /// <summary>
    /// 验证空负载抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_NullPayload_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => CreateBus().PublishAsync<string>(null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("payload");
    }

    /// <summary>
    /// 验证定向发布空插件标识抛出参数异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishTo_BlankPluginId_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => CreateBus().PublishToAsync(" ", "x", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证定向发布空负载抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishTo_NullPayload_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => CreateBus().PublishToAsync("p", (string)null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("payload");
    }

    /// <summary>
    /// 验证处理器异常被隔离且不影响其他订阅者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_HandlerThrows_IsolatesFailure(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new List<string>();
        bus.Subscribe<string>((_, _) => throw new InvalidOperationException("boom"));
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add(payload); });

        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["hello"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证处理器取消异常向上传播
    /// </summary>
    [Test]
    public async Task Publish_HandlerThrowsOperationCanceled_Propagates()
    {
        var bus = CreateBus();
        bus.Subscribe<string>((_, cancellationToken) => { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(() => bus.PublishAsync("hello", cts.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证处理器超时被放弃计为失败且不阻塞其他订阅者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_HandlerExceedsTimeout_IsAbandonedAndDoesNotBlockOthers(CancellationToken cancellationToken)
    {
        var options = new FurionEventOptions { HandlerTimeout = TimeSpan.FromMilliseconds(150) };
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, options: options);
        var received = new List<string>();

        bus.Subscribe<string>(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }, "slow");
        bus.Subscribe<string>(async (payload, _) =>
        {
            await Task.CompletedTask;
            received.Add(payload);
        }, "fast");

        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["hello"], CollectionOrdering.Matching);

        var slow = bus.GetDeliveryStatistics("slow");
        await Assert.That(slow.Failed).IsEqualTo(1);
        await Assert.That(slow.Delivered).IsEqualTo(0);
    }

    /// <summary>
    /// 验证订阅方归属取消不中断广播，后续订阅者仍收到事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_SubscriberOwnershipCanceled_DoesNotInterruptBroadcast(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new List<string>();
        bus.Subscribe<string>(async (_, token) =>
        {
            await bus.RemoveAllAsync("p1");
            token.ThrowIfCancellationRequested();
        }, "p1");
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add(payload); }, "p2");

        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["hello"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证退订句柄生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unsubscribe_PreventsFurtherDelivery(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new List<string>();
        var subscription = bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add(payload); });

        subscription.Dispose();
        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(received).IsEmpty();
    }

    /// <summary>
    /// 验证清理插件订阅只移除归属对应插件的
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RemoveAll_RemovesOnlyMatchingPluginSubscriptions(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new List<string>();
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add("p1:" + payload); }, "p1");
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add("p2:" + payload); }, "p2");

        await bus.RemoveAllAsync("p1");
        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["p2:hello"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证清理空插件标识抛出参数异常
    /// </summary>
    [Test]
    public async Task RemoveAll_BlankPluginId_ThrowsArgumentException()
    {
        var exception = (await Assert.That(() => CreateBus().RemoveAllAsync(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证订阅计数按类型与总量统计
    /// </summary>
    [Test]
    public async Task SubscriptionCount_ReturnsCountsByTypeAndTotal()
    {
        var bus = CreateBus();
        bus.Subscribe<string>((_, _) => Task.CompletedTask);
        bus.Subscribe<int>((_, _) => Task.CompletedTask);
        bus.Subscribe<int>((_, _) => Task.CompletedTask);

        await Assert.That(bus.SubscriptionCount(typeof(string))).IsEqualTo(1);
        await Assert.That(bus.SubscriptionCount(typeof(int))).IsEqualTo(2);
        await Assert.That(bus.SubscriptionCount(typeof(bool))).IsEqualTo(0);
        await Assert.That(bus.SubscriptionCount()).IsEqualTo(3);
    }

    /// <summary>
    /// 验证带归属插件的订阅在定向发布时可达
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishTo_AttributedSubscription_ReceivesTargetedEvent(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var received = new List<string>();
        bus.Subscribe<string>(async (payload, _) => { await Task.CompletedTask; received.Add(payload); }, "p1");

        await bus.PublishToAsync("p1", "hello", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["hello"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证同一顺序分区内的处理器再次按序发布被拒绝而不是死锁
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_ReentrantPublish_ThrowsPartitionReentrant(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var observed = new TaskCompletionSource<FurionEventException>(TaskCreationOptions.RunContinuationsAsynchronously);
        bus.Subscribe<string>(async (_, _) =>
        {
            try
            {
                await bus.PublishOrderedAsync("nested", "partition", cancellationToken);
            }
            catch (FurionEventException exception)
            {
                observed.TrySetResult(exception);
            }
        });

        await bus.PublishOrderedAsync("outer", "partition", cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        var exception = await observed.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(exception.Code).IsEqualTo("event.partition_reentrant");
    }

    /// <summary>
    /// 验证交替分区重入被立即拒绝而不是等处理器超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_AlternatingPartitionRecursion_IsRejectedWithoutStalling(CancellationToken cancellationToken)
    {
        var bus = CreateBus();
        var observed = new TaskCompletionSource<FurionEventException>(TaskCreationOptions.RunContinuationsAsynchronously);
        bus.Subscribe<string>(async (payload, _) =>
        {
            if (payload == "outer")
            {
                await bus.PublishOrderedAsync("nested", "second", cancellationToken);
            }
            else if (payload == "nested")
            {
                try
                {
                    await bus.PublishOrderedAsync("again", "first", cancellationToken);
                }
                catch (FurionEventException exception)
                {
                    observed.TrySetResult(exception);
                }
            }
        });

        var started = Stopwatch.GetTimestamp();
        await bus.PublishOrderedAsync("outer", "first", cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(started);
        var exception = await observed.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(exception.Code).IsEqualTo("event.partition_reentrant");
        await Assert.That(elapsed < TimeSpan.FromSeconds(2)).IsTrue()
            .Because($"alternating partitions must be rejected without waiting for the handler timeout; actual {elapsed.TotalSeconds:0.##}s");
    }

    /// <summary>
    /// 验证按插件统计同时包含显式与隐式订阅
    /// </summary>
    [Test]
    public async Task CountPluginSubscriptions_CountsTypedAndAllSubscriptions()
    {
        var bus = CreateBus();
        using var typed = bus.Subscribe<string>((_, _) => Task.CompletedTask, "p1");
        using var other = bus.Subscribe<int>((_, _) => Task.CompletedTask, "p1");

        await Assert.That(bus.CountPluginSubscriptions("p1")).IsEqualTo(2);
    }

    /// <summary>
    /// 验证泛型事件订阅快照使用类型全名
    /// </summary>
    [Test]
    public async Task GetSubscriptions_GenericEvent_UsesFullNameAsEventType()
    {
        var bus = CreateBus();
        bus.Subscribe<GenericProbe<int>>((_, _) => Task.CompletedTask);
        var fullName = typeof(GenericProbe<int>).FullName!;

        var subscriptions = bus.GetSubscriptions(new FurionEventSubscriptionQuery { EventType = fullName });
        var single = (await Assert.That(subscriptions).HasSingleItem())!;

        await Assert.That(single.EventType).IsEqualTo(fullName)
            .Because("the event type filter and the subscription snapshot must use the same type name");
    }

    /// <summary>
    /// 泛型事件测试负载
    /// </summary>
    /// <param name="Value">负载值</param>
    private sealed record GenericProbe<T>(T Value);
}
