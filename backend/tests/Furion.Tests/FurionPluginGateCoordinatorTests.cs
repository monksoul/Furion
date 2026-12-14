// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心变更门控测试
/// </summary>
/// <remarks>
/// 变更锁串行执行管理操作，同一异步流程重入时明确失败。
/// </remarks>
public sealed class FurionPluginGateCoordinatorTests
{
    /// <summary>
    /// 验证变更锁未释放时第二个管理操作不会进入
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusiveAsync_SecondOperationWaitsUntilRelease(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = 0;

        var first = gate.RunExclusiveAsync(async () =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            return 1;
        }, cancellationToken);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        var second = gate.RunExclusiveAsync(() =>
        {
            Interlocked.Exchange(ref secondEntered, 1);
            return Task.FromResult(2);
        }, cancellationToken);

        var completed = await Task.WhenAny(second, Task.Delay(100, cancellationToken));
        await Assert.That(completed).IsNotSameReferenceAs(second);
        await Assert.That(Volatile.Read(ref secondEntered)).IsEqualTo(0);

        release.TrySetResult();
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(results).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(Volatile.Read(ref secondEntered)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证恢复超时后的许可所有权
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusive_WhenPauseResumeTimesOut_DoesNotReleasePermitOwnedByAnotherOperation(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(
            NullLogger.Instance,
            changeGateWaitTimeout: TimeSpan.FromMilliseconds(300));
        var semaphore = (SemaphoreSlim)typeof(FurionPluginGateCoordinator)
            .GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(gate)!;
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var competitorAcquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = gate.RunExclusiveAsync(async () =>
        {
            var pause = await gate.PauseAsync(cancellationToken);
            paused.TrySetResult();
            await competitorAcquired.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            await Assert.That(async () => await pause.DisposeAsync())
                .ThrowsExactly<FurionPluginOperationException>();
            return 1;
        }, cancellationToken);

        await paused.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await semaphore.WaitAsync(cancellationToken);
        competitorAcquired.TrySetResult();

        await Assert.That(await first.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken)).IsEqualTo(1);
        var thirdEntered = 0;
        var third = gate.RunExclusiveAsync(() =>
        {
            Interlocked.Exchange(ref thirdEntered, 1);
            return Task.FromResult(3);
        }, cancellationToken);
        var winner = await Task.WhenAny(third, Task.Delay(200, cancellationToken));

        await Assert.That(winner).IsNotSameReferenceAs(third)
            .Because("the timed-out outer operation must not release the permit still owned by the second operation.");
        await Assert.That(Volatile.Read(ref thirdEntered)).IsEqualTo(0);

        _ = semaphore.Release();
        await Assert.That(await third.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken)).IsEqualTo(3);
        await Assert.That(Volatile.Read(ref thirdEntered)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证 HTTP 请求内嵌套管理操作按重入快速拒绝
    /// </summary>
    /// <remarks>
    /// 同一 HTTP 请求内已持锁时再调管理操作，必须立刻抛重入异常。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusiveAsync_NestedCallInsideHttpRequest_ThrowsReentrancyWithoutWaiting(CancellationToken cancellationToken)
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance, accessor);
        Exception? captured = null;
        var elapsed = TimeSpan.Zero;

        await gate.RunExclusiveAsync(async () =>
        {
            var started = Stopwatch.GetTimestamp();
            var inner = gate.RunExclusiveAsync(() => Task.FromResult(2), cancellationToken);
            var completed = await Task.WhenAny(inner, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
            elapsed = Stopwatch.GetElapsedTime(started);
            captured = completed == inner ? await FurionExceptionCapture.CaptureAsync(() => inner) : null;
            return 1;
        }, cancellationToken);

        await Assert.That(captured).IsTypeOf<FurionPluginOperationException>();
        await Assert.That(elapsed < TimeSpan.FromSeconds(2)).IsTrue()
            .Because($"Nested management calls inside an HTTP request must fail fast but took {elapsed}.");
    }

    /// <summary>
    /// 验证暂停期间新管理操作在屏障外等待，恢复后按序进入
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PauseAsync_BlocksSecondOperationUntilResumed(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance);
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = 0;

        var first = gate.RunExclusiveAsync(async () =>
        {
            await using var pause = await gate.PauseAsync(cancellationToken);
            paused.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            return 1;
        }, cancellationToken);

        await paused.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        var second = gate.RunExclusiveAsync(() =>
        {
            Interlocked.Exchange(ref secondEntered, 1);
            return Task.FromResult(2);
        }, cancellationToken);

        var completed = await Task.WhenAny(second, Task.Delay(100, cancellationToken));
        await Assert.That(completed).IsNotSameReferenceAs(second);
        await Assert.That(Volatile.Read(ref secondEntered)).IsEqualTo(0);

        release.TrySetResult();
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(results).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(Volatile.Read(ref secondEntered)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证已持锁时嵌套管理操作按重入拒绝且不清除外层持锁标记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NestedRunExclusive_Reentrancy_KeepsHeldFlag(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance);
        var heldFlag = (AsyncLocal<bool>)typeof(FurionPluginGateCoordinator)
            .GetField("_gateHeld", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(gate)!;

        heldFlag.Value = true;
        try
        {
            await Assert.That(() => gate.RunExclusiveAsync(() => Task.FromResult(2), cancellationToken))
                .ThrowsExactly<FurionPluginOperationException>();

            await Assert.That(gate.IsHeld).IsTrue()
                .Because("a rejected reentrant call must not clear the outer held flag.");
        }
        finally
        {
            heldFlag.Value = false;
        }
    }

    /// <summary>
    /// 验证暂停恢复重新取得变更锁时的等待有上限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Pause_ResumeWaitsBounded(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance, changeGateWaitTimeout: TimeSpan.FromMilliseconds(300));
        var heldField = (AsyncLocal<bool>)typeof(FurionPluginGateCoordinator)
            .GetField("_gateHeld", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(gate)!;
        var semaphore = (SemaphoreSlim)typeof(FurionPluginGateCoordinator)
            .GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(gate)!;
        heldField.Value = true;
        try
        {
            await semaphore.WaitAsync(cancellationToken);
            var pause = await gate.PauseAsync(cancellationToken);
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var started = Stopwatch.GetTimestamp();
                var exception = (await Assert.That(async () => await pause.DisposeAsync())
                    .ThrowsExactly<FurionPluginOperationException>())!;
                var elapsed = Stopwatch.GetElapsedTime(started);

                await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginChangeGateBusyCode);
                await Assert.That(elapsed < TimeSpan.FromSeconds(2)).IsTrue()
                    .Because($"resuming a paused gate must not wait forever, but took {elapsed}.");
            }
            finally
            {
                _ = semaphore.Release();
            }

            heldField.Value = false;
            await gate.RunExclusiveAsync(() => Task.FromResult(1), cancellationToken);
        }
        finally
        {
            heldField.Value = false;
        }
    }

    /// <summary>
    /// 验证暂停恢复超时后不再重复释放变更锁
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusive_WhenPauseResumeTimesOut_DoesNotReleaseGateTwice(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance, changeGateWaitTimeout: TimeSpan.FromMilliseconds(300));
        var semaphore = (SemaphoreSlim)typeof(FurionPluginGateCoordinator)
            .GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(gate)!;

        var first = await gate.RunExclusiveAsync(async () =>
        {
            var pause = await gate.PauseAsync(cancellationToken);
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                await Assert.That(async () => await pause.DisposeAsync()).ThrowsExactly<FurionPluginOperationException>();
            }
            finally
            {
                _ = semaphore.Release();
            }

            return 1;
        }, cancellationToken);

        await Assert.That(first).IsEqualTo(1);
        var second = await gate.RunExclusiveAsync(() => Task.FromResult(2), cancellationToken);
        await Assert.That(second).IsEqualTo(2)
            .Because("a timed-out resume must not leave an extra gate permit behind");
    }

    /// <summary>
    /// 验证未持有变更锁时不能暂停
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PauseAsync_WithoutHolding_Throws(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance);

        await Assert.That(async () => await gate.PauseAsync(cancellationToken).AsTask()).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证同一异步流程重入变更锁时抛出重入异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusiveAsync_Reentrant_Throws(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance);

        await Assert.That(() => gate.RunExclusiveAsync(
            () => gate.RunExclusiveAsync(() => Task.FromResult(1), cancellationToken),
            cancellationToken)).ThrowsExactly<FurionPluginOperationException>();
    }

    /// <summary>
    /// 验证插件回调内调管理操作时立刻抛重入异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusiveAsync_FromPluginCallback_ThrowsImmediately(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance);
        Exception? captured = null;
        var elapsed = TimeSpan.Zero;

        await FurionPluginWatchdog.RunLifecycleAsync(
            async token =>
            {
                var started = Stopwatch.GetTimestamp();
                captured = await FurionExceptionCapture.CaptureAsync(() => gate.RunExclusiveAsync(() => Task.FromResult(1), token));
                elapsed = Stopwatch.GetElapsedTime(started);
            },
            TimeSpan.FromSeconds(10),
            "reentrant-plugin",
            FurionDefaults.WatchdogActivationPhase,
            NullLogger.Instance,
            TimeProvider.System,
            cancellationToken);

        await Assert.That(captured).IsTypeOf<FurionPluginOperationException>();
        await Assert.That(elapsed < TimeSpan.FromSeconds(2)).IsTrue().Because($"Reentrancy must fail fast but took {elapsed}.");
    }

    /// <summary>
    /// 验证非正数等待上限在构造时抛出参数越界异常
    /// </summary>
    /// <param name="seconds">等待上限秒数</param>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Constructor_NonPositiveTimeout_ThrowsArgumentOutOfRangeException(int seconds)
    {
        var exception = (await Assert.That(() => new FurionPluginGateCoordinator(NullLogger.Instance, changeGateWaitTimeout: TimeSpan.FromSeconds(seconds))).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("changeGateWaitTimeout");
    }

    /// <summary>
    /// 验证门控等待超过上限时抛出带稳定错误码的操作异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusiveAsync_GateBusyBeyondTimeout_ThrowsStableCode(CancellationToken cancellationToken)
    {
        var gate = new FurionPluginGateCoordinator(NullLogger.Instance, changeGateWaitTimeout: TimeSpan.FromMilliseconds(100));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var holder = gate.RunExclusiveAsync(async () =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            return 1;
        }, cancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        try
        {
            var rejected = await FurionExceptionCapture.CaptureAsync(() => gate.RunExclusiveAsync(() => Task.FromResult(2), cancellationToken));

            await Assert.That(rejected).IsTypeOf<FurionPluginOperationException>();
            await Assert.That(((FurionPluginOperationException)rejected!).Code).IsEqualTo(FurionDefaults.PluginChangeGateBusyCode);
        }
        finally
        {
            release.TrySetResult();
            await holder.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
    }
}
