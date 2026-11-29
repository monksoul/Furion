// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 验证插件故障隔离守卫的单元测试
/// </summary>
/// <remarks>
/// 验证守卫对四种结局的分类与限时释放，回调异常不抛出到调用方。
/// 同步释放挂死时丢到线程池限时处理，不拖死调用线程。
/// </remarks>
public sealed class FurionPluginGuardTests
{
    /// <summary>
    /// 验证限时内完成返回完成结局
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardAsync_CompletesInTime_ReturnsCompleted(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();
        var observed = false;

        var outcome = await FurionPluginWatchdog.GuardAsync(_ =>
        {
            observed = true;
            return Task.CompletedTask;
        }, GuardCall(timeProvider, cancellationToken: cancellationToken));

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Completed);
        await Assert.That(observed).IsTrue();
    }

    /// <summary>
    /// 验证回调抛异常返回故障结局且不抛出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardAsync_Faults_ReturnsFaultedWithoutThrowing(CancellationToken cancellationToken)
    {
        var outcome = await FurionPluginWatchdog.GuardAsync(
            _ => Task.FromException(new InvalidOperationException("boom")),
            GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken));

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Faulted);
        await Assert.That(outcome.Exception).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>
    /// 验证宿主取消返回取消结局
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardAsync_HostCancellation_ReturnsCanceled(CancellationToken cancellationToken)
    {
        using var host = new CancellationTokenSource();
        var pending = FurionPluginWatchdog.GuardAsync(
            token => Task.Delay(Timeout.InfiniteTimeSpan, token),
            GuardCall(new FakeTimeProvider(), cancellationToken: host.Token));

        host.Cancel();
        var outcome = await pending.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Canceled);
    }

    /// <summary>
    /// 验证超时返回超时结局并向回调发出取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardAsync_Timeout_ReturnsTimedOutAndSignalsCancellation(CancellationToken cancellationToken)
    {
        var cancellationObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeProvider = new FakeTimeProvider();
        var pending = FurionPluginWatchdog.GuardAsync(async token =>
        {
            using var registration = token.Register(() => cancellationObserved.TrySetResult());
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, GuardCall(timeProvider, TimeSpan.FromMilliseconds(80), cancellationToken: cancellationToken));

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        var outcome = await pending.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.TimedOut);
        await Assert.That(outcome.Exception).IsTypeOf<FurionPluginOperationException>();
        await Assert.That(SpinWait.SpinUntil(() => cancellationObserved.Task.IsCompleted, TimeSpan.FromSeconds(5))).IsTrue().Because("The callback must observe cancellation after the guard timeout.");
    }

    /// <summary>
    /// 验证空对象与不可释放对象按完成返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_NonDisposable_ReturnsCompleted(CancellationToken cancellationToken)
    {
        var call = GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken);

        await Assert.That((await FurionPluginWatchdog.DisposeResourceAsync(null, call)).Status).IsEqualTo(FurionPluginGuardStatus.Completed);
        await Assert.That((await FurionPluginWatchdog.DisposeResourceAsync(new object(), call)).Status).IsEqualTo(FurionPluginGuardStatus.Completed);
    }

    /// <summary>
    /// 验证异步可释放对象正常释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_AsyncDisposable_Completes(CancellationToken cancellationToken)
    {
        var resource = new AsyncResource();

        var outcome = await FurionPluginWatchdog.DisposeResourceAsync(
            resource, GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken));

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Completed);
        await Assert.That(resource.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证异步释放抛异常返回故障且不抛出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_AsyncDisposableThrows_ReturnsFaulted(CancellationToken cancellationToken)
    {
        var resource = new AsyncResource(throws: new InvalidOperationException("dispose boom"));

        var outcome = await FurionPluginWatchdog.DisposeResourceAsync(
            resource, GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken));

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Faulted);
        await Assert.That(resource.Disposed).IsFalse();
    }

    /// <summary>
    /// 验证异步释放挂死到时放弃并返回超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_AsyncDisposableHangs_ReturnsTimedOut(CancellationToken cancellationToken)
    {
        var resource = new HangingAsyncResource();
        try
        {
            var timeProvider = new FakeTimeProvider();
            var pending = FurionPluginWatchdog.DisposeResourceAsync(
                resource, GuardCall(timeProvider, TimeSpan.FromMilliseconds(80), cancellationToken: cancellationToken));

            timeProvider.Advance(TimeSpan.FromMilliseconds(81));
            var outcome = await pending.AsTask().WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

            await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.TimedOut);
        }
        finally
        {
            resource.Release();
        }
    }

    /// <summary>
    /// 验证同步可释放对象在线程池限时释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_SyncDisposable_Completes(CancellationToken cancellationToken)
    {
        var resource = new SyncResource();

        var outcome = await FurionPluginWatchdog.DisposeResourceAsync(
            resource, GuardCall(new FakeTimeProvider(), TimeSpan.FromSeconds(5), cancellationToken: cancellationToken));

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Completed);
        await Assert.That(resource.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证同步释放抛异常返回故障且不抛出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_SyncDisposableThrows_ReturnsFaulted(CancellationToken cancellationToken)
    {
        var resource = new SyncResource(throws: new InvalidOperationException("sync dispose boom"));

        var outcome = await FurionPluginWatchdog.DisposeResourceAsync(
            resource, GuardCall(new FakeTimeProvider(), TimeSpan.FromSeconds(5), cancellationToken: cancellationToken));

        await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.Faulted);
        await Assert.That(resource.Disposed).IsFalse();
    }

    /// <summary>
    /// 验证同步释放阻塞到时放弃且不拖死调用线程
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeResourceAsync_SyncDisposableHangs_ReturnsTimedOut(CancellationToken cancellationToken)
    {
        var resource = new HangingSyncResource();
        try
        {
            var timeProvider = new FakeTimeProvider();
            var pending = FurionPluginWatchdog.DisposeResourceAsync(
                resource, GuardCall(timeProvider, TimeSpan.FromMilliseconds(80), cancellationToken: cancellationToken));

            timeProvider.Advance(TimeSpan.FromMilliseconds(81));
            var outcome = await pending.AsTask().WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

            await Assert.That(outcome.Status).IsEqualTo(FurionPluginGuardStatus.TimedOut);
            await Assert.That(resource.Disposed).IsFalse();
        }
        finally
        {
            resource.Release();
        }
    }

    /// <summary>
    /// 验证故障结局不抛出，调用方无需捕获即可继续处理下一个对象
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardAsync_MultipleFaults_AllReturnOutcomesAndContinue(CancellationToken cancellationToken)
    {
        var outcomes = new List<FurionPluginGuardStatus>();

        foreach (var index in Enumerable.Range(1, 3))
        {
            var current = index;
            var outcome = await FurionPluginWatchdog.GuardAsync(
                _ => Task.FromException(new InvalidOperationException($"fault {current}")),
                GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken));
            outcomes.Add(outcome.Status);
        }

        await Assert.That(outcomes).IsEquivalentTo([FurionPluginGuardStatus.Faulted, FurionPluginGuardStatus.Faulted, FurionPluginGuardStatus.Faulted], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证调用描述参数校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardAsync_InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        await Assert.That(() => FurionPluginWatchdog.GuardAsync(null!, GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken))).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionPluginWatchdog.GuardAsync(_ => Task.CompletedTask, GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken, pluginId: " "))).ThrowsExactly<ArgumentException>();
        await Assert.That(() => FurionPluginWatchdog.GuardAsync(_ => Task.CompletedTask, GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken, phase: " "))).ThrowsExactly<ArgumentException>();
        await Assert.That(() => FurionPluginWatchdog.GuardAsync(_ => Task.CompletedTask, GuardCall(new FakeTimeProvider(), cancellationToken: cancellationToken, timeout: TimeSpan.Zero))).ThrowsExactly<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// 构造守卫调用描述
    /// </summary>
    /// <param name="timeProvider">时间提供器</param>
    /// <param name="timeout">超时上限</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">看门狗阶段</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static FurionPluginGuardCall GuardCall(
        TimeProvider timeProvider,
        TimeSpan? timeout = null,
        string pluginId = "demo",
        string phase = FurionDefaults.WatchdogDisposePhase,
        ILogger? logger = null,
        CancellationToken cancellationToken = default) =>
        new(pluginId, phase, timeout ?? TimeSpan.FromSeconds(5), logger ?? NullLogger.Instance, timeProvider, CancellationToken: cancellationToken);

    /// <summary>
    /// 测试用异步可释放资源
    /// </summary>
    /// <remarks>
    /// 替换真实异步资源，DisposeAsync 默认把 Disposed 置真。
    /// 传入异常时直接抛这个异常，验证守卫对正常与故障两种异步释放结局的分类。
    /// </remarks>
    /// <param name="throws">释放时抛出的异常，默认空表示正常释放</param>
    private sealed class AsyncResource(Exception? throws = null) : IAsyncDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            if (throws is not null)
            {
                return ValueTask.FromException(throws);
            }

            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 测试用异步可释放资源，释放挂起直到显式放行
    /// </summary>
    /// <remarks>
    /// DisposeAsync 返回挂在同步信号上的任务，不调用 Release 就一直不完成。
    /// 验证守卫对挂死的异步释放按时放弃并返回超时结局。
    /// 测试结束必须调用 Release 放行，否则用例挂死。
    /// </remarks>
    private sealed class HangingAsyncResource : IAsyncDisposable
    {
        /// <summary>
        /// 放行信号
        /// </summary>
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 释放挂起任务
        /// </summary>
        public void Release() => _gate.TrySetResult();

        /// <inheritdoc />
        public ValueTask DisposeAsync() => new(_gate.Task);
    }

    /// <summary>
    /// 测试用同步可释放资源
    /// </summary>
    /// <remarks>
    /// 替换真实同步资源，Dispose 默认把 Disposed 置真。
    /// 传入异常时直接抛这个异常，验证守卫对正常与故障两种同步释放结局的分类。
    /// </remarks>
    /// <param name="throws">释放时抛出的异常，默认空表示正常释放</param>
    private sealed class SyncResource(Exception? throws = null) : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public void Dispose()
        {
            if (throws is not null)
            {
                throw throws;
            }

            Disposed = true;
        }
    }

    /// <summary>
    /// 测试用同步可释放资源，释放阻塞直到显式放行
    /// </summary>
    /// <remarks>
    /// Dispose 在同步信号上等待，不调用 Release 就一直阻塞，守卫把它丢到线程池限时释放。
    /// 验证守卫对挂死的同步释放按时放弃，且不拖死调用线程。
    /// 同步信号最多等 30 秒，测试漏放行时最迟 30 秒自行解除。
    /// 测试结束必须调用 Release 放行，否则用例挂死。
    /// </remarks>
    private sealed class HangingSyncResource : IDisposable
    {
        /// <summary>
        /// 阻塞信号
        /// </summary>
        /// <remarks>
        /// 释放线程在门处最多阻塞 30 秒，测试漏放行时最迟 30 秒自行解除。
        /// </remarks>
        private readonly ManualResetEventSlim _gate = new();

        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <summary>
        /// 放行阻塞的释放线程
        /// </summary>
        public void Release()
        {
            _gate.Set();
            _gate.Dispose();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _gate.Wait(TimeSpan.FromSeconds(30));
            Disposed = true;
        }
    }
}
