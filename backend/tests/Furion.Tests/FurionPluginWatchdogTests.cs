// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 插件看门狗限时能力测试
/// </summary>
/// <remarks>
/// 看门狗指给插件回调设一个最长等待时间，超时就放弃并记录。
/// 覆盖生命周期限时、端点调用限时、放弃观察与记录持久化失败。
/// 插件无论做什么都不能拖死宿主。
/// </remarks>
public sealed class FurionPluginWatchdogTests
{
    /// <summary>
    /// 验证限时内完成回调正常返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_CompletesInTime_Returns(CancellationToken cancellationToken)
    {
        var observed = false;

        var timeProvider = new FakeTimeProvider();
        await FurionPluginWatchdog.RunLifecycleAsync(async _ =>
        {
            observed = true;
            await Task.CompletedTask;
        }, TimeSpan.FromSeconds(5), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, timeProvider, cancellationToken);

        await Assert.That(observed).IsTrue();
    }

    /// <summary>
    /// 验证限时内失败回调异常原样上抛
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_FaultsInTime_Rethrows(CancellationToken cancellationToken)
    {
        await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.FromException(new InvalidOperationException("boom")), TimeSpan.FromSeconds(5), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, new FakeTimeProvider(), cancellationToken)).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证宿主取消照常传播
    /// </summary>
    [Test]
    public async Task RunLifecycleAsync_HostCancellation_Propagates()
    {
        using var host = new CancellationTokenSource();
        var pending = FurionPluginWatchdog.RunLifecycleAsync(cancellationToken => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken), TimeSpan.FromSeconds(30), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, new FakeTimeProvider(), host.Token);
        host.Cancel();

        await Assert.That(() => pending).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证限时内完成返回真
    /// </summary>
    [Test]
    public async Task WaitWithinTimeoutAsync_EarlyCompletion_ReturnsTrue()
    {
        var completed = await FurionPluginWatchdog.WaitWithinTimeoutAsync(Task.CompletedTask, TimeSpan.FromMinutes(5), new FakeTimeProvider());

        await Assert.That(completed).IsTrue();
    }

    /// <summary>
    /// 验证超时未完成返回假
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WaitWithinTimeoutAsync_Timeout_ReturnsFalse(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();

        var waitTask = FurionPluginWatchdog.WaitWithinTimeoutAsync(Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken), TimeSpan.FromMilliseconds(30), timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(31));
        var completed = await waitTask;

        await Assert.That(completed).IsFalse();
    }

    /// <summary>
    /// 验证限时等待参数校验
    /// </summary>
    [Test]
    public async Task WaitWithinTimeoutAsync_InvalidArguments_Throw()
    {
        var exception = (await Assert.That(() => FurionPluginWatchdog.WaitWithinTimeoutAsync(null!, TimeSpan.FromSeconds(1), TimeProvider.System)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("task");
        var exception2 = (await Assert.That(() => FurionPluginWatchdog.WaitWithinTimeoutAsync(Task.CompletedTask, TimeSpan.FromSeconds(1), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("timeProvider");
    }

    /// <summary>
    /// 验证单插件在途放弃调用达到上限后插件被隔离
    /// </summary>
    /// <remarks>
    /// 被放弃的处理器不会立刻结束，半挂插件可以持续累积它们，达到上限后必须停止继续接收请求，
    /// 否则处理器、请求作用域与计时器会无限堆积。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AbandonedInvocations_AreCappedPerPlugin(CancellationToken cancellationToken)
    {
        var pluginId = "abandon-cap-" + Guid.NewGuid().ToString("N");
        try
        {
            for (var index = 0; index < FurionAbandonedInvocationCensus.Cap; index++)
            {
                var timeProvider = new FakeTimeProvider();
                var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
                var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, () => hang.Task, TimeSpan.FromMilliseconds(80), pluginId, NullLogger.Instance, timeProvider);
                timeProvider.Advance(TimeSpan.FromMilliseconds(81));
                await Assert.That(await guard.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)).IsFalse();
            }

            await Assert.That(FurionInvocationTimeoutQuarantine.IsQuarantined(pluginId)).IsTrue()
                .Because("After the abandonment cap is reached the plugin must stop accepting requests instead of accumulating more abandoned handlers.");

            var probeContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
            var allowed = await FurionPluginWatchdog.GuardHttpRequestAsync(
                probeContext,
                static () => Task.CompletedTask,
                TimeSpan.FromMilliseconds(80),
                pluginId,
                NullLogger.Instance,
                new FakeTimeProvider());

            await Assert.That(allowed).IsFalse();
            await Assert.That(probeContext.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
            FurionAbandonedInvocationCensus.Clear(pluginId);
        }
    }

    /// <summary>
    /// 验证处理器在首个 await 前同步自旋时被观测为停滞并隔离
    /// </summary>
    /// <remarks>
    /// 首个 await 之前的同步代码在当前线程执行，宿主取消不了。
    /// 看门狗只能按"同步段滞留超过限时"判定停滞、隔离插件并让后续请求快速失败。
    /// 自旋线程由测试进程回收，本用例刻意不回收它。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SynchronousSpin_IsObservedAndQuarantined(CancellationToken cancellationToken)
    {
        var pluginId = "synchronous-spin-" + Guid.NewGuid().ToString("N");
        var entered = new ManualResetEventSlim(false);
        try
        {
            _ = Task.Run(() =>
            {
                var spinningContext = new DefaultHttpContext();
                spinningContext.Response.Body = new MemoryStream();
                _ = FurionPluginWatchdog.GuardHttpRequestAsync(
                    spinningContext,
                    () =>
                    {
                        entered.Set();
                        while (true) // furion-wait-discipline-ignore: deliberate stall payload for the watchdog | 为何有界: 载荷刻意常驻，用例凭已进入信号、400 毫秒观察窗与 100 毫秒限时判定，不依赖它自行结束
                        {
                            Thread.SpinWait(1000);
                            Thread.Sleep(5); // furion-wait-discipline-ignore: deliberate stall payload for the watchdog | 为何有界: 同上，判定完成后不再依赖该载荷，进程退出即回收
                        }
                    },
                    TimeSpan.FromMilliseconds(100),
                    pluginId,
                    NullLogger.Instance,
                    TimeProvider.System);
            }, cancellationToken);

            await Assert.That(entered.Wait(TimeSpan.FromSeconds(5))).IsTrue();
            await Task.Delay(400, cancellationToken);

            var probeContext = new DefaultHttpContext();
            probeContext.Response.Body = new MemoryStream();
            var allowed = await FurionPluginWatchdog.GuardHttpRequestAsync(
                probeContext,
                static () => Task.CompletedTask,
                TimeSpan.FromMilliseconds(100),
                pluginId,
                NullLogger.Instance,
                TimeProvider.System);

            await Assert.That(allowed).IsFalse()
                .Because("A handler stuck before its first await must be observed as stalled; otherwise the host cannot isolate the plugin.");
            await Assert.That(probeContext.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
            await Assert.That(FurionInvocationTimeoutQuarantine.IsQuarantined(pluginId)).IsTrue();
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
            FurionInvocationStallMonitor.Clear(pluginId);
        }
    }

    /// <summary>
    /// 验证插件注册的阻塞取消回调不会拖住超时判定
    /// </summary>
    /// <remarks>
    /// 调用 <c>CancellationTokenSource.Cancel</c> 会在调用线程同步执行回调，插件注册一个阻塞回调就能把看门狗挂死。
    /// 取消在线程池执行并有界等待，超时必须在限期内抛出。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CancelSafely_BlockingCallback_DoesNotBlockTimeoutEnforcement(CancellationToken cancellationToken)
    {
        var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeProvider = new FakeTimeProvider();
        var runTask = FurionPluginWatchdog.RunLifecycleAsync(async token =>
        {
            using var registration = token.Register(() => release.Wait(TimeSpan.FromSeconds(10)));
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, TimeSpan.FromMilliseconds(80), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, timeProvider, cancellationToken);

        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            var started = Stopwatch.GetTimestamp();
            timeProvider.Advance(TimeSpan.FromMilliseconds(81));
            var enforcementElapsed = Stopwatch.GetElapsedTime(started);

            await Assert.That(enforcementElapsed < TimeSpan.FromSeconds(3)).IsTrue()
                .Because($"The watchdog must enforce its timeout without running plugin cancellation callbacks inline; enforcement took {enforcementElapsed}.");

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
            while (!runTask.IsCompleted && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20, cancellationToken);
            }

            await Assert.That(runTask.IsCompleted).IsTrue()
                .Because("A blocking cancellation callback must not stop the watchdog from enforcing the timeout.");
            await Assert.That(runTask.IsFaulted).IsTrue();
            await Assert.That(runTask.Exception!.GetBaseException()).IsTypeOf<FurionPluginOperationException>();
        }
        finally
        {
            release.Set();
        }
    }

    /// <summary>
    /// 验证超时抛出看门狗异常并向回调发出取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_Timeout_ThrowsWatchdogTimeoutAndCancels(CancellationToken cancellationToken)
    {
        var cancellationObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var timeProvider = new FakeTimeProvider();
        var runTask = FurionPluginWatchdog.RunLifecycleAsync(async cancellationToken =>
        {
            using var registration = cancellationToken.Register(() => cancellationObserved.TrySetResult());
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }, TimeSpan.FromMilliseconds(80), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, timeProvider, cancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        var exception = (await Assert.That(() => runTask).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
        await Assert.That(SpinWait.SpinUntil(() => cancellationObserved.Task.IsCompleted, TimeSpan.FromSeconds(5))).IsTrue().Because("The callback must observe cancellation after the watchdog timeout.");
    }

    /// <summary>
    /// 验证放弃之后才启动的回调仍能观测到取消
    /// </summary>
    /// <remarks>
    /// 取消源在放弃时点保持可注册，迟启动的回调注册到已取消的令牌上立即触发。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_Timeout_LateStartingCallbackStillObservesCancellation(CancellationToken cancellationToken)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeProvider = new FakeTimeProvider();

        var runTask = FurionPluginWatchdog.RunLifecycleAsync(async cancellationToken =>
        {
            entered.TrySetResult();
            await proceed.Task;
            using var registration = cancellationToken.Register(() => cancellationObserved.TrySetResult());
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }, TimeSpan.FromMilliseconds(80), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, timeProvider, cancellationToken);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        await Assert.That(() => runTask).ThrowsExactly<FurionPluginOperationException>();
        proceed.TrySetResult();

        await Assert.That(SpinWait.SpinUntil(() => cancellationObserved.Task.IsCompleted, TimeSpan.FromSeconds(5))).IsTrue().Because("A callback that starts after the abandonment must still observe cancellation.");
    }

    /// <summary>
    /// 验证被放弃任务不结束时取消源在宽限期到后释放
    /// </summary>
    /// <remarks>
    /// 宽限期内不释放，迟启动的回调还能注册。
    /// 宽限期到仍未结束则释放。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_Timeout_HungCallback_ReleasesCancellationAfterGrace(CancellationToken cancellationToken)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logger = new GraceLogger();
        var timeProvider = new FakeTimeProvider();
        var runTask = FurionPluginWatchdog.RunLifecycleAsync(async _ =>
        {
            entered.TrySetResult();
            await new TaskCompletionSource().Task;
        }, TimeSpan.FromMilliseconds(80), "demo", FurionDefaults.WatchdogStartupPhase, logger, timeProvider, cancellationToken);

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        await Assert.That(() => runTask).ThrowsExactly<FurionPluginOperationException>();

        await Assert.That(logger.GraceReleases).IsEqualTo(0);
        timeProvider.Advance(TimeSpan.FromSeconds(31));
        await Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref logger.GraceReleases) == 1, TimeSpan.FromSeconds(5))).IsTrue().Because("The cancellation source must be released after the grace window when the orphan callback never finishes.");
    }

    /// <summary>
    /// 记录日志级别与正文的日志记录器
    /// </summary>
    /// <remarks>
    /// 供放弃观察类用例断言结局是否被记录、记录在什么级别。
    /// </remarks>
    private class RecordingLogger : ILogger
    {
        /// <summary>
        /// 已记录的日志条目
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries)
            {
                Entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }

    /// <summary>
    /// 记录事件总线日志的记录器
    /// </summary>
    private sealed class RecordingEventBusLogger : RecordingLogger, ILogger<FurionEventBus>;

    /// <summary>
    /// 记录宽限期释放次数的日志记录器
    /// </summary>
    private sealed class GraceLogger : ILogger
    {
        /// <summary>
        /// 宽限期释放次数
        /// </summary>
        public int GraceReleases;

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (formatter(state, exception).Contains("released after the grace window", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref GraceReleases);
            }
        }
    }

    /// <summary>
    /// 验证不理会取消的同步死循环回调超时后被放弃且只进入一次
    /// </summary>
    /// <remarks>
    /// 托管线程无法在进程内安全中止，看门狗只能限时放弃。
    /// 被放弃的插件由注册中心隔离为失败态且不再重入。
    /// 进程级保护靠宿主停止与进程型插件的整树终止。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_NonCooperativeSpin_IsAbandonedWithoutReentry(CancellationToken cancellationToken)
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var enteredCount = 0;
        const string pluginId = "watchdog-non-cooperative";
        try
        {
            var runTask = FurionPluginWatchdog.RunLifecycleAsync(_ =>
            {
                Interlocked.Increment(ref enteredCount);
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(30));
                return Task.CompletedTask;
            }, TimeSpan.FromMilliseconds(200), pluginId, FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, TimeProvider.System, cancellationToken);

            await Assert.That(entered.Wait(TimeSpan.FromSeconds(5), cancellationToken)).IsTrue().Because("The watchdog callback did not start on the thread pool.");
            var exception = (await Assert.That(() => runTask).ThrowsExactly<FurionPluginOperationException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
            await Assert.That(Volatile.Read(ref enteredCount)).IsEqualTo(1);
            await Assert.That(FurionAbandonedCallbackRegistry.GetPhases(pluginId)).Contains(FurionDefaults.WatchdogStartupPhase);
        }
        finally
        {
            release.Set();
            FurionAbandonedCallbackRegistry.Remove(pluginId);
        }
    }

    /// <summary>
    /// 验证参数校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunLifecycleAsync_InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(null!, TimeSpan.FromSeconds(1), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, TimeProvider.System, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("callback");
        var exception2 = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.CompletedTask, TimeSpan.FromSeconds(1), " ", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, TimeProvider.System, cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("pluginId");
        var exception3 = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.CompletedTask, TimeSpan.FromSeconds(1), "demo", " ", NullLogger.Instance, TimeProvider.System, cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("phase");
        var exception4 = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.CompletedTask, TimeSpan.FromSeconds(1), "demo", FurionDefaults.WatchdogStartupPhase, null!, TimeProvider.System, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("logger");
        var exception5 = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.CompletedTask, TimeSpan.Zero, "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, TimeProvider.System, cancellationToken)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("timeout");
        var exception6 = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.CompletedTask, TimeSpan.FromSeconds(-1), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, TimeProvider.System, cancellationToken)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("timeout");
        var exception7 = (await Assert.That(() => FurionPluginWatchdog.RunLifecycleAsync(_ => Task.CompletedTask, TimeSpan.FromSeconds(1), "demo", FurionDefaults.WatchdogStartupPhase, NullLogger.Instance, null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception7.ParamName).IsEqualTo("timeProvider");
    }

    /// <summary>
    /// 验证放弃观察已完成任务不写日志
    /// </summary>
    [Test]
    public async Task ObserveAbandonedAsync_CompletedTask_LogsNothing()
    {
        var logger = new RecordingLogger();

        await FurionPluginWatchdog.ObserveAbandonedAsync(Task.CompletedTask, null, "demo", FurionDefaults.WatchdogStartupPhase, logger);

        await Assert.That(logger.Entries).IsEmpty();
    }

    /// <summary>
    /// 验证放弃观察已取消任务只写调试日志
    /// </summary>
    [Test]
    public async Task ObserveAbandonedAsync_CanceledTask_LogsDebug()
    {
        var logger = new RecordingLogger();

        await FurionPluginWatchdog.ObserveAbandonedAsync(Task.FromCanceled(new CancellationToken(canceled: true)), null, "demo", FurionDefaults.WatchdogStartupPhase, logger);

        await Assert.That(logger.Entries).Contains(static entry => entry.Level == LogLevel.Debug && entry.Message.Contains("observed cancellation", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证放弃观察已失败任务写出带插件标识的错误日志
    /// </summary>
    [Test]
    public async Task ObserveAbandonedAsync_FaultedTask_LogsErrorWithAttribution()
    {
        var logger = new RecordingLogger();

        await FurionPluginWatchdog.ObserveAbandonedAsync(Task.FromException(new InvalidOperationException("late")), null, "demo", FurionDefaults.WatchdogStartupPhase, logger);

        await Assert.That(logger.Entries).Contains(static entry => entry.Level == LogLevel.Error
            && entry.Message.Contains("demo", StringComparison.Ordinal)
            && entry.Message.Contains("failed after the watchdog timeout", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端点处理器放弃观察按结局分级记录
    /// </summary>
    [Test]
    public async Task ObserveInvocationAsync_SettledTasks_LogsByOutcome()
    {
        var completed = new RecordingLogger();
        await FurionPluginWatchdog.ObserveInvocationAsync(Task.CompletedTask, "demo", completed);
        await Assert.That(completed.Entries).IsEmpty();

        var faulted = new RecordingLogger();
        await FurionPluginWatchdog.ObserveInvocationAsync(Task.FromException(new InvalidOperationException("late")), "demo", faulted);
        await Assert.That(faulted.Entries).Contains(static entry => entry.Level == LogLevel.Debug
            && entry.Message.Contains("finished after its request scope", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证插件承载的 HTTP 请求不被标记成插件回调上下文
    /// </summary>
    /// <remarks>
    /// 标记只属于生命周期与事件回调。
    /// 若请求处理也被标记，管理面端点自身会被判成「插件代码在驱动管理面」。
    /// 一次安装或卸载都会被 <c>plugin.administration_reentrant</c> 拒绝。
    /// </remarks>
    [Test]
    public async Task GuardHttpRequestAsync_DoesNotMarkPluginCallbackContext()
    {
        var context = new DefaultHttpContext();
        var observed = false;

        var guarded = await FurionPluginWatchdog.GuardHttpRequestAsync(
            context,
            () =>
            {
                observed = FurionPluginCallbackContext.IsActive;
                return Task.CompletedTask;
            },
            TimeSpan.FromSeconds(5),
            "demo",
            NullLogger.Instance,
            TimeProvider.System);

        await Assert.That(guarded).IsTrue();
        await Assert.That(observed).IsFalse();
    }

    /// <summary>
    /// 验证 HTTP 守卫参数校验
    /// </summary>
    [Test]
    public async Task GuardHttpRequestAsync_InvalidArguments_Throw()
    {
        var context = new DefaultHttpContext();
        var exception = (await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(null!, static () => Task.CompletedTask, TimeSpan.FromSeconds(1), "demo", NullLogger.Instance, TimeProvider.System)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("httpContext");
        var exception2 = (await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(context, null!, TimeSpan.FromSeconds(1), "demo", NullLogger.Instance, TimeProvider.System)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("invoke");
        var exception3 = (await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(context, static () => Task.CompletedTask, TimeSpan.FromSeconds(1), " ", NullLogger.Instance, TimeProvider.System)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("pluginId");
        var exception4 = (await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(context, static () => Task.CompletedTask, TimeSpan.FromSeconds(1), "demo", null!, TimeProvider.System)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("logger");
        var exception5 = (await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(context, static () => Task.CompletedTask, TimeSpan.Zero, "demo", NullLogger.Instance, TimeProvider.System)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("timeout");
        var exception6 = (await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(context, static () => Task.CompletedTask, TimeSpan.FromSeconds(1), "demo", NullLogger.Instance, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("timeProvider");
    }

    /// <summary>
    /// 验证同步完成的处理直通返回真
    /// </summary>
    [Test]
    public async Task GuardHttpRequestAsync_SyncCompletion_ReturnsTrue()
    {
        var context = new DefaultHttpContext();

        var completed = await FurionPluginWatchdog.GuardHttpRequestAsync(context, static () => Task.CompletedTask, TimeSpan.FromSeconds(5), "demo", NullLogger.Instance, new FakeTimeProvider());

        await Assert.That(completed).IsTrue();
    }

    /// <summary>
    /// 验证限时内异步完成的处理返回真
    /// </summary>
    [Test]
    public async Task GuardHttpRequestAsync_CompletionWithinLimit_ReturnsTrue()
    {
        var context = new DefaultHttpContext();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, () => finish.Task, TimeSpan.FromSeconds(5), "demo", NullLogger.Instance, new FakeTimeProvider());
        finish.SetResult();

        var completed = await guard;

        await Assert.That(completed).IsTrue();
    }

    /// <summary>
    /// 验证处理抛异常时异常原样上抛
    /// </summary>
    [Test]
    public async Task GuardHttpRequestAsync_FaultsInTime_Rethrows()
    {
        var context = new DefaultHttpContext();

        await Assert.That(() => FurionPluginWatchdog.GuardHttpRequestAsync(context, static () => Task.FromException(new InvalidOperationException("boom")), TimeSpan.FromSeconds(5), "demo", NullLogger.Instance, new FakeTimeProvider())).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证超时取消处理器的令牌，且只取消本次投递
    /// </summary>
    /// <remarks>
    /// 归属取消源可取消时，超时仍必须让处理器收到取消。
    /// 归属源本身不能被这次超时取消。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunEventHandlerAsync_Timeout_CancelsHandlerToken_WhenOnlyOwnershipCancellable(CancellationToken cancellationToken)
    {
        using var ownership = new CancellationTokenSource();
        var timeProvider = new FakeTimeProvider();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<CancellationToken, Task> handler = async token =>
        {
            using var registration = token.Register(static state => ((TaskCompletionSource)state!).TrySetResult(), canceled);
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        };

        var run = FurionPluginWatchdog.RunEventHandlerAsync(handler, TimeSpan.FromMilliseconds(80), "event-timeout-" + Guid.NewGuid().ToString("N"),
            new object(), NullLogger.Instance, timeProvider, ownership: ownership.Token, caller: CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));

        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(outcome).IsEqualTo(FurionEventHandlerOutcome.TimedOut);
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(ownership.IsCancellationRequested).IsFalse()
            .Because("a delivery timeout must cancel only this delivery, never the plugin ownership source.");
    }

    /// <summary>
    /// 验证无外部取消令牌时超时仍取消处理器令牌
    /// </summary>
    /// <remarks>
    /// 归属与调用方令牌都不可取消时，超时取消仍必须送达处理器。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunEventHandlerAsync_Timeout_CancelsHandlerToken_WhenNoTokenCancellable(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<CancellationToken, Task> handler = async token =>
        {
            using var registration = token.Register(static state => ((TaskCompletionSource)state!).TrySetResult(), canceled);
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        };

        var run = FurionPluginWatchdog.RunEventHandlerAsync(handler, TimeSpan.FromMilliseconds(80), "event-timeout-none-" + Guid.NewGuid().ToString("N"),
            new object(), NullLogger.Instance, timeProvider, ownership: CancellationToken.None, caller: CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));

        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(outcome).IsEqualTo(FurionEventHandlerOutcome.TimedOut);
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    }

    /// <summary>
    /// 验证处理器自己抛出的取消异常计为故障而不是取消
    /// </summary>
    [Test]
    public async Task RunEventHandlerAsync_HandlerThrowsOwnCancellation_IsFaulted()
    {
        var outcome = await FurionPluginWatchdog.RunEventHandlerAsync(
            static _ => Task.FromException(new OperationCanceledException("handler-owned")),
            TimeSpan.FromSeconds(1),
            "demo",
            new object(),
            NullLogger.Instance,
            TimeProvider.System,
            null,
            null,
            CancellationToken.None,
            CancellationToken.None);

        await Assert.That(outcome).IsEqualTo(FurionEventHandlerOutcome.Faulted);
    }

    /// <summary>
    /// 验证事件处理器放弃达上限后隔离并只记一次跳过日志
    /// </summary>
    /// <remarks>
    /// 达到上限后跳过后续投递。
    /// 跳过日志每个隔离周期记录一次。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EventHandlers_ReachAbandonCap_QuarantineAndSkipFurtherDeliveries(CancellationToken cancellationToken)
    {
        var pluginId = "event-abandon-cap-" + Guid.NewGuid().ToString("N");
        var busLogger = new RecordingEventBusLogger();
        var bus = new FurionEventBus(busLogger);
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var invoked = 0;
        using var subscription = bus.Subscribe<string>(
            (_, _) =>
            {
                Interlocked.Increment(ref invoked);
                return Task.CompletedTask;
            },
            pluginId);
        try
        {
            await bus.PublishAsync("probe-before-quarantine", cancellationToken);
            await Assert.That(Volatile.Read(ref invoked)).IsEqualTo(1);

            for (var index = 0; index < FurionAbandonedInvocationCensus.Cap; index++)
            {
                var outcome = await FurionPluginWatchdog.RunEventHandlerAsync(
                    _ => never.Task,
                    TimeSpan.FromMilliseconds(60),
                    pluginId,
                    "payload-" + index,
                    NullLogger.Instance,
                    TimeProvider.System,
                    ownership: CancellationToken.None,
                    caller: cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

                await Assert.That(outcome).IsEqualTo(FurionEventHandlerOutcome.TimedOut);
            }

            await Assert.That(FurionInvocationTimeoutQuarantine.IsQuarantined(pluginId)).IsTrue()
                .Because("After the abandonment cap is reached event deliveries must stop accumulating handler tasks.");
            await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId))
                .IsEqualTo(FurionAbandonedInvocationCensus.Cap);

            for (var index = 0; index < 3; index++)
            {
                await bus.PublishAsync("probe-after-quarantine-" + index, cancellationToken);
            }

            await Assert.That(Volatile.Read(ref invoked)).IsEqualTo(1)
                .Because("Deliveries to a quarantined plugin must be skipped without starting its handler.");
            var skipNotices = busLogger.Entries.Count(entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("quarantined", StringComparison.Ordinal)
                && entry.Message.Contains("skipped", StringComparison.Ordinal));
            await Assert.That(skipNotices).IsEqualTo(1)
                .Because("The quarantine skip notice must be logged once per plugin, not once per event.");
        }
        finally
        {
            never.TrySetResult();
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
            FurionAbandonedInvocationCensus.Clear(pluginId);
            subscription.Dispose();
        }
    }

    /// <summary>
    /// 验证处理超时未响应时回写标准 504
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_TimeoutBeforeResponse_ReturnsFalseAndWritesGatewayTimeout(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var lifetime = new RecordingLifetimeFeature();
        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        var originalBody = context.Response.Body;
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), hang);

        var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, () => hang.Task, TimeSpan.FromMilliseconds(80), "demo", NullLogger.Instance, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        var completed = await guard.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(completed).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
        await Assert.That(context.Response.Body).IsSameReferenceAs(originalBody);
        await Assert.That(lifetime.Aborted).IsFalse().Because("A completed 504 response must stay readable; only an already-started response is aborted.");
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync(cancellationToken);
        await Assert.That(body).Contains("Plugin handler timed out");
        await Assert.That(body.Split("Plugin handler timed out", StringSplitOptions.None).Length - 1).IsEqualTo(1);
    }

    /// <summary>
    /// 验证超时写 504 后取消处理器读取的请求令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_Timeout_CancelsHandlerRequestToken(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, async () =>
        {
            using var registration = context.RequestAborted.Register(() => canceled.TrySetResult());
            await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
        }, TimeSpan.FromMilliseconds(80), "demo", NullLogger.Instance, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));

        await Assert.That(await guard.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)).IsFalse();
        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(canceled.Task).IsCompleted().Because("the handler must observe cancellation after the 504 response is written");
    }

    /// <summary>
    /// 验证响应已开始的处理器超时经 Kestrel 断开连接
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Compile_HandlerTimeoutAfterResponseStarted_AbortsConnection(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion(options => options.PluginCall.InvocationTimeout = TimeSpan.FromMilliseconds(100));
        var app = builder.Build();
        app.UseFurion();
        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        source.Add(FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/hang-write", Handler = "WatchdogRouteFixtures:HangAfterWriteAsync", Anonymous = true }, typeof(WatchdogRouteFixtures).Assembly, app.Services));
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.First() + "/furion/demo/hang-write");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[64];
            var exception = await FurionExceptionCapture.CaptureAsync(async () =>
            {
                while (await stream.ReadAsync(buffer, cancellationToken) > 0)
                {
                }
            });

            await Assert.That(exception).IsNotNull();
            await Assert.That(exception is IOException || (exception is HttpRequestException { InnerException: IOException })).IsTrue();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            await app.DisposeAsync();
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证守卫中间件按归属元数据限时并按看门狗类别记录日志
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InvocationGuardMiddleware_PluginMetadata_TimeoutWritesGatewayTimeoutUnderWatchdogCategory(CancellationToken cancellationToken)
    {
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), hang);
        var timeProvider = new FakeTimeProvider();
        var services = new ServiceCollection().AddSingleton<TimeProvider>(timeProvider).BuildServiceProvider();
        var factory = new TrackingLoggerFactory();
        var options = new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                InvocationTimeout = TimeSpan.FromMilliseconds(80)
            }
        };
        var middleware = new FurionPluginInvocationGuardMiddleware(_ => hang.Task, options, factory);
        var context = new DefaultHttpContext();
        context.RequestServices = services;
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo")), "demo-hang"));

        var guarded = middleware.InvokeAsync(context);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        await guarded.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status504GatewayTimeout);
        await Assert.That(factory.Categories).Contains("Furion.Watchdog");
    }

    /// <summary>
    /// 验证回写前二次采样发现响应已开始时断开连接且不回写 504
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_TimeoutAfterLateResponseStarted_AbortsWithoutGatewayTimeout(CancellationToken cancellationToken)
    {
        var timeProvider = new FakeTimeProvider();
        var response = new StartedResponseFeature();
        var lifetime = new RecordingLifetimeFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(response);
        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.Body = new MemoryStream();
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), hang);

        var guard = FurionPluginWatchdog.GuardHttpRequestAsync(context, () => hang.Task, TimeSpan.FromMilliseconds(80), "demo", NullLogger.Instance, timeProvider);
        timeProvider.Advance(TimeSpan.FromMilliseconds(81));
        var completed = await guard;

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync(cancellationToken);

        await Assert.That(completed).IsFalse();
        await Assert.That(response.Samples >= 1).IsTrue();
        await Assert.That(lifetime.Aborted).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(body).DoesNotContain("Plugin handler timed out");
    }

    /// <summary>
    /// 验证 HTTP 处理器在线程池上启动
    /// </summary>
    /// <remarks>
    /// 处理器在线程池执行，守卫线程不被处理器占用。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_StartsHandlerOnPoolThread(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var context = new DefaultHttpContext();
        var handlerThreadId = 0;
        var handlerRanOnPool = false;

        var completed = await FurionPluginWatchdog.GuardHttpRequestAsync(
            context,
            () =>
            {
                handlerThreadId = Environment.CurrentManagedThreadId;
                handlerRanOnPool = Thread.CurrentThread.IsThreadPoolThread;
                return Task.CompletedTask;
            },
            TimeSpan.FromSeconds(5),
            "demo",
            NullLogger.Instance,
            TimeProvider.System);

        await Assert.That(completed).IsTrue();
        await Assert.That(handlerRanOnPool).IsTrue();
        await Assert.That(handlerThreadId).IsGreaterThan(0);
    }

    /// <summary>
    /// 验证同进程多宿主按请求作用域写入各自观测目标
    /// </summary>
    [Test]
    public async Task Observation_TwoHosts_RoutesByRequestScope()
    {
        var firstStore = new FurionWatchdogMonitorStore(new FurionWatchdogOptions());
        var secondStore = new FurionWatchdogMonitorStore(new FurionWatchdogOptions());
        var firstBus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var secondBus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var first = FurionWatchdogObservation.Attach(firstStore, firstBus);
        var second = FurionWatchdogObservation.Attach(secondStore, secondBus);

        using (second.BeginRequestScope())
        {
            var token = await FurionWatchdogObservation.GuardAsync(new FurionWatchdogGuardRecord(
                "demo",
                FurionDefaults.WatchdogInvocationPhase,
                "observation-test",
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddSeconds(5)));

            await Assert.That(token).IsNotNull();
            await Assert.That(secondStore.GetGuards("demo")).HasSingleItem();
            await Assert.That(firstStore.GetGuards("demo")).IsEmpty();
        }

        using (first.BeginRequestScope())
        {
            var token = await FurionWatchdogObservation.GuardAsync(new FurionWatchdogGuardRecord(
                "demo",
                FurionDefaults.WatchdogInvocationPhase,
                "observation-test",
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddSeconds(5)));

            await Assert.That(token).IsNotNull();
            await Assert.That(firstStore.GetGuards("demo")).HasSingleItem();
            await Assert.That(secondStore.GetGuards("demo")).HasSingleItem();
        }

        first.Dispose();
        await Assert.That(secondStore.GetGuards("demo")).HasSingleItem();
        second.Dispose();
    }

    /// <summary>
    /// 验证记录持久化失败被吞掉且取消照常传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PersistSafelyAsync_StoreFailure_SwallowsAndCancellationPropagates(CancellationToken cancellationToken)
    {
        var record = new FurionPluginRecord { PluginId = "demo", Manifest = TestHelpers.Manifest("demo"), State = FurionPluginState.Failed, InstallPath = "C:\\x", InstalledAtUtc = DateTimeOffset.UtcNow, Failure = "boom" };

        await FurionPluginRegistry.PersistSafelyAsync(record, new ThrowingStore(new IOException("disk full")), NullLogger<FurionPluginRegistry>.Instance, cancellationToken);
        await Assert.That(() => FurionPluginRegistry.PersistSafelyAsync(record, new ThrowingStore(new OperationCanceledException()), NullLogger<FurionPluginRegistry>.Instance, cancellationToken)).ThrowsExactly<OperationCanceledException>();
    }

    /// <summary>
    /// 记录创建记录器时类别名的测试日志工厂
    /// </summary>
    /// <remarks>
    /// 替换真实工厂，创建记录器时收集类别名并返回空日志。
    /// 用例断言守卫超时日志落在 <c>Furion.Watchdog</c> 类别下。
    /// </remarks>
    private sealed class TrackingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 已创建的日志记录器类别清单
        /// </summary>
        public List<string> Categories { get; } = [];

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName)
        {
            Categories.Add(categoryName);
            return NullLogger.Instance;
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// 恒报已开始的测试响应特性
    /// </summary>
    /// <remarks>
    /// 每次读取是否已开始都采样加一并返回真。
    /// 用例断言守卫回写前二次采样发现已开始时断开连接且不回写 504。
    /// </remarks>
    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        /// <summary>
        /// 采样次数
        /// </summary>
        private int _samples;

        /// <summary>
        /// 采样次数
        /// </summary>
        public int Samples => Volatile.Read(ref _samples);

        /// <inheritdoc />
        public override bool HasStarted { get { Interlocked.Increment(ref _samples); return true; } }
    }

    /// <summary>
    /// 记录连接是否断开的测试生命周期特性
    /// </summary>
    /// <remarks>
    /// 替换真实特性，断开只把断开标志置真，请求取消令牌可随意赋值。
    /// 用例读取断开标志，断言守卫超时后已断开连接。
    /// </remarks>
    private sealed class RecordingLifetimeFeature : IHttpRequestLifetimeFeature
    {
        /// <summary>
        /// 是否已断开连接
        /// </summary>
        public bool Aborted { get; private set; }

        /// <inheritdoc />
        public CancellationToken RequestAborted { get; set; }

        /// <inheritdoc />
        public void Abort() => Aborted = true;
    }

    /// <summary>
    /// 验证超时交接后守卫不访问已释放的取消源
    /// </summary>
    /// <remarks>
    /// 超时路径先把取消源交给观察器，观察器可在处理器已完成时立即释放。
    /// 守卫不能在交接之后再读取消源的令牌。
    /// </remarks>
    [Test]
    public async Task HttpGuard_HandlerCompletesDuringTimeoutHandoff_NeverThrows()
    {
        for (var iteration = 0; iteration < 50; iteration++)
        {
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();
            var completion = new TaskCompletionSource();
            var guard = FurionPluginWatchdog.GuardHttpRequestAsync(
                context,
                () =>
                {
                    context.RequestAborted.Register(static state => ((TaskCompletionSource)state!).TrySetResult(), completion);
                    return completion.Task;
                },
                TimeSpan.FromMilliseconds(10),
                "handoff-" + iteration,
                NullLogger.Instance,
                TimeProvider.System);

            var completed = await guard;

            await Assert.That(completed).IsFalse();
        }
    }

    /// <summary>
    /// 测试用插件记录存储，保存时固定抛异常
    /// </summary>
    /// <remarks>
    /// 替换真实存储，读取与删除不实现，保存直接抛构造传入的异常。
    /// 用例断言记录持久化失败被吞掉且取消照常传播。
    /// </remarks>
    /// <param name="exception">抛出的异常</param>
    private sealed class ThrowingStore(Exception exception) : IFurionPluginStore
    {
        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken) => Task.FromException(exception);

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
