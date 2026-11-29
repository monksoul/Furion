// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 看门狗阻塞路径的死锁回归测试
/// </summary>
/// <remarks>
/// 在没有消息泵的同步上下文上，阻塞调用必须限时返回。
/// </remarks>
public sealed class FurionWatchdogBlockingDeadlockTests
{
    /// <summary>
    /// 阻塞守护在没有消息泵的同步上下文上不挂死
    /// </summary>
    [Test]
    public async Task GuardBlocking_WithoutMessagePump_ReturnsWithinDeadline()
    {
        var call = new FurionPluginGuardCall(
            "deadlock-plugin",
            FurionDefaults.WatchdogDisposePhase,
            TimeSpan.FromSeconds(3),
            NullLogger.Instance,
            TimeProvider.System);

        FurionPluginGuardOutcome outcome = default;
        var worker = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new NonPumpingSynchronizationContext());
            outcome = FurionPluginWatchdog.GuardBlocking(static () => Thread.Sleep(200), call); // furion-wait-discipline-ignore: fixed 200ms probe so the guarded task is still pending | 为何有界: 固定 200 毫秒，外层 Join 与用例超时双重上限
        })
        { IsBackground = true };
        worker.Start();

        var joined = worker.Join(TimeSpan.FromSeconds(20));
        await Assert.That(joined).IsTrue().Because("the blocking guard must not wait forever on a message-pump-less synchronization context");
        await Assert.That(outcome.Succeeded).IsTrue();
    }

    /// <summary>
    /// 验证取消回调阻塞时等待不阻塞调用线程
    /// </summary>
    [Test]
    public async Task CancelCallbackBlocks_GuardReturnsWithinTimeoutWithoutThreadStarvation()
    {
        using var source = new CancellationTokenSource();
        using var callbackStarted = new ManualResetEventSlim();
        source.Token.Register(() =>
        {
            callbackStarted.Set();
            Thread.Sleep(600); // furion-wait-discipline-ignore: 取消回调必须占住调用线程 600 毫秒，才能证明等待改异步后调用线程不阻塞 | 为何有界: 固定 600 毫秒一次，外层用例 5 秒上限
        });
        var stopwatch = Stopwatch.StartNew();

        var cancellation = FurionPluginWatchdog.CancelSafelyAsync(
            source,
            "blocked-cancel",
            FurionDefaults.WatchdogEventPhase,
            NullLogger.Instance);
        var callElapsed = stopwatch.ElapsedMilliseconds;

        await cancellation.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        await Assert.That(callbackStarted.IsSet).IsTrue();
        await Assert.That(callElapsed).IsLessThan(100)
            .Because("the calling thread must not be blocked while the cancellation callback is still running.");
        await Assert.That(stopwatch.ElapsedMilliseconds).IsLessThan(2000);
    }

    /// <summary>
    /// 只接收不回投的同步上下文
    /// </summary>
    private sealed class NonPumpingSynchronizationContext : SynchronizationContext
    {
        /// <inheritdoc />
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }
}
