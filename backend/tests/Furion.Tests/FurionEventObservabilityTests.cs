// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 看门狗观测广播的可观测性测试
/// </summary>
/// <remarks>
/// 超时、放弃与隔离事件不允许占用请求路径，订阅者挂住时看门狗必须照常返回。
/// </remarks>
public sealed class FurionEventObservabilityTests
{
    /// <summary>
    /// 验证订阅者挂住时超时观测不阻塞请求路径
    /// </summary>
    /// <remarks>
    /// 修复前超时路径会 <c>await</c> 事件广播，订阅者挂 5 秒就把已超时的请求再拖 5 秒，
    /// 修复后事件只入有界队列，看门狗按自己的限时返回。
    /// 事件通过后台消费者入队，给有界等待留出调度时间。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TimeoutObservation_DoesNotBlockOnSubscribers(CancellationToken cancellationToken)
    {
        var bus = new BlockingEventBus();
        var store = new NullWatchdogStore();
        using var handle = FurionWatchdogObservation.Attach(store, bus);
        var timeProvider = new FakeTimeProvider();
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var started = Stopwatch.GetTimestamp();
        var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, () => hang.Task, TimeSpan.FromMilliseconds(80), "observation-demo", NullLogger.Instance, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        var allowed = await guard.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(allowed).IsFalse();
        await Assert.That(elapsed < TimeSpan.FromSeconds(8)).IsTrue()
            .Because($"Timeout observation must not wait for subscribers; the guard took {elapsed} and must return well before the 10 second wait.");

        var publishDeadline = Stopwatch.GetTimestamp();
        while (Volatile.Read(ref bus.PublishStarted) == 0 && Stopwatch.GetElapsedTime(publishDeadline) < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(10, cancellationToken);
        }

        await Assert.That(Volatile.Read(ref bus.PublishStarted)).IsGreaterThanOrEqualTo(1)
            .Because("The timeout event must still be handed to the bus on the background consumer.");
    }

    /// <summary>
    /// 广播会挂住的测试事件总线
    /// </summary>
    private sealed class BlockingEventBus : TestEventBusBase
    {
        /// <summary>
        /// 已开始的广播次数
        /// </summary>
        public int PublishStarted;

        /// <inheritdoc />
        public override IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null) => SubscribeCore(handler);

        /// <inheritdoc />
        protected override IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler) => new NoopSubscription();

        /// <inheritdoc />
        public override Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref PublishStarted);
            return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task;
        }

        /// <inheritdoc />
        public override Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>
    /// 不做任何事的取消订阅句柄
    /// </summary>
    private sealed class NoopSubscription : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// 只记录超时的观测存储
    /// </summary>
    private sealed class NullWatchdogStore : IFurionWatchdogMonitorStore
    {
        /// <inheritdoc />
        public void RecordTimeout(FurionWatchdogTimeoutRecord record)
        {
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionWatchdogTimeoutRecord> QueryTimeouts(FurionWatchdogTimeoutQuery query) => [];

        /// <inheritdoc />
        public string? RegisterGuard(FurionWatchdogGuardRecord guard) => null;

        /// <inheritdoc />
        public void CompleteGuard(string? guardToken)
        {
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionWatchdogGuardRecord> GetGuards(string? pluginId) => [];

        /// <inheritdoc />
        public void Remove(string pluginId)
        {
        }
    }
}
