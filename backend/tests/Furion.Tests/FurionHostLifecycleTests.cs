// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Time.Testing;
using System.ComponentModel;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 宿主受管重启生命周期组件的测试
/// </summary>
/// <remarks>
/// 进程拉起与退出经注入的进程控制替身，不拉起真实进程。
/// 停机延迟期间被取消时放弃停机，宿主保持运行。
/// </remarks>
public sealed class FurionHostLifecycleTests
{
    /// <summary>
    /// 验证空生命周期抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullLifetime_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionHostLifecycle(null!, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("lifetime");
    }

    /// <summary>
    /// 验证空事件总线抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullBus_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionHostLifecycle(new FakeHostApplicationLifetime(), null!, NullLogger<FurionHostLifecycle>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("eventBus");
    }

    /// <summary>
    /// 验证空日志记录器抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionHostLifecycle(new FakeHostApplicationLifetime(), new FurionEventBus(NullLogger<FurionEventBus>.Instance), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证拉起失败返回假且事件仍发布
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_LaunchFails_KeepsHostRunning(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl();
        var lifetime = new FakeHostApplicationLifetime();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var restarts = 0;
        using var subscription = bus.Subscribe<FurionHostRestartingEvent>((_, _) =>
        {
            restarts++;
            return Task.CompletedTask;
        });
        var restarter = new FurionHostLifecycle(lifetime, bus, NullLogger<FurionHostLifecycle>.Instance, null, control);
        var result = await restarter.RestartAsync(cancellationToken);
        await Assert.That(result.Restarted).IsFalse();
        await Assert.That(restarts).IsEqualTo(1);
        await Assert.That(lifetime.StopCalls).IsEqualTo(0);

        var second = await restarter.RestartAsync(cancellationToken);
        await Assert.That(second.Restarted).IsFalse();
        await Assert.That(result.Code).IsEqualTo(FurionDefaults.HostRestartFailedCode);
        await Assert.That(second.Code).IsEqualTo(FurionDefaults.HostRestartFailedCode);
    }

    /// <summary>
    /// 验证交接提交后就绪失败不允许再次拉起
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_ReadinessFailsAfterPrepared_DoesNotAllowSecondLaunch(CancellationToken cancellationToken)
    {
        var launches = 0;
        var control = new FakeProcessControl
        {
            FailAfterLaunched = true,
            Start = _ =>
            {
                launches++;
                return true;
            }
        };
        var restarter = new FurionHostLifecycle(
            new FakeHostApplicationLifetime(),
            new FurionEventBus(NullLogger<FurionEventBus>.Instance),
            NullLogger<FurionHostLifecycle>.Instance,
            null,
            control);

        var first = await restarter.RestartAsync(cancellationToken);

        await Assert.That(first.Restarted).IsFalse();
        await Assert.That(first.HandoverCommitted).IsTrue();
        await Assert.That(first.Code).IsEqualTo(FurionDefaults.HostRestartHandoverCommittedCode);
        await Assert.That(launches).IsEqualTo(1);

        var second = await restarter.RestartAsync(cancellationToken);

        await Assert.That(second.Restarted).IsFalse();
        await Assert.That(second.HandoverCommitted).IsTrue();
        await Assert.That(second.Code).IsEqualTo(FurionDefaults.HostRestartInProgressCode);
        await Assert.That(launches).IsEqualTo(1).Because("a committed handover must not allow a second launch");
        await Assert.That(second.FailureReason).Contains("already in progress");
    }

    /// <summary>
    /// 验证交接提交后的异常返回不可重试结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_ExceptionAfterHandover_ReturnsNonRetryableResult(CancellationToken cancellationToken)
    {
        var launches = 0;
        var control = new FakeProcessControl
        {
            Start = _ =>
            {
                launches++;
                return true;
            },
            ThrowAfterLaunched = new TimeoutException("Readiness signal timed out.")
        };
        var restarter = new FurionHostLifecycle(
            new FakeHostApplicationLifetime(),
            new FurionEventBus(NullLogger<FurionEventBus>.Instance),
            NullLogger<FurionHostLifecycle>.Instance,
            null,
            control);

        var first = await restarter.RestartAsync(cancellationToken);

        await Assert.That(first.Restarted).IsFalse();
        await Assert.That(first.HandoverCommitted).IsTrue();
        await Assert.That(first.Code).IsEqualTo(FurionDefaults.HostRestartHandoverCommittedCode);
        await Assert.That(first.FailureReason).Contains("handover committed");
        await Assert.That(launches).IsEqualTo(1);

        var second = await restarter.RestartAsync(cancellationToken);

        await Assert.That(second.Restarted).IsFalse();
        await Assert.That(second.HandoverCommitted).IsTrue();
        await Assert.That(second.Code).IsEqualTo(FurionDefaults.HostRestartInProgressCode);
        await Assert.That(second.FailureReason).Contains("already in progress");
        await Assert.That(launches).IsEqualTo(1);
    }

    /// <summary>
    /// 验证进程路径缺失时如实返回失败原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartSelfCore_BlankProcessPath_FailsHonestly(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl();
        var blank = await FurionHostLifecycle.TryStartSelfCoreAsync(null, [], control, null, null, cancellationToken);
        await Assert.That(blank.Success).IsFalse();
        await Assert.That(blank.FailureReason).Contains("unavailable");
        var whitespace = await FurionHostLifecycle.TryStartSelfCoreAsync(" ", [], control, null, null, cancellationToken);
        await Assert.That(whitespace.Success).IsFalse();
        await Assert.That(whitespace.FailureReason).Contains("unavailable");
    }

    /// <summary>
    /// 验证拉起成功后捕获启动参数与环境变量
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartSelfCore_Success_CapturesStartInfo(CancellationToken cancellationToken)
    {
        ProcessStartInfo? captured = null;
        var control = new FakeProcessControl
        {
            Start = info =>
            {
                captured = info;
                return true;
            }
        };
        var result = await FurionHostLifecycle.TryStartSelfCoreAsync(@"C:\app\host.exe", ["--urls", "http://127.0.0.1:0"], control, null, null, cancellationToken);
        await Assert.That(result.Success).IsTrue();
        await Assert.That(result.FailureReason).IsNull();
        await Assert.That(captured).IsNotNull();
        await Assert.That(captured.FileName).IsEqualTo(@"C:\app\host.exe");
        await Assert.That([.. captured.ArgumentList]).IsEquivalentTo(["--urls", "http://127.0.0.1:0"], CollectionOrdering.Matching);
        await Assert.That(captured.UseShellExecute).IsFalse();
        await Assert.That(captured.Environment[FurionHostLifecycle.RestartParentProcessIdEnvironmentVariable]).IsEqualTo(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        await Assert.That(captured.Environment[FurionDefaults.RestartWaitVariable]).IsEqualTo(((int)new FurionHostLifecycleOptions().ShutdownWaitTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 验证按启动程序区分是否保留入口程序集参数
    /// </summary>
    [Test]
    public async Task BuildRelaunchArguments_StripsEntryAssemblyOnlyForAppHost()
    {
        var appHost = FurionHostLifecycle.BuildRelaunchArguments(@"C:\app\host.exe", [@"C:\app\host.dll", "--urls", "http://127.0.0.1:0"]);
        await Assert.That(appHost).IsEquivalentTo(["--urls", "http://127.0.0.1:0"], CollectionOrdering.Matching);

        var muxer = FurionHostLifecycle.BuildRelaunchArguments(@"C:\Program Files\dotnet\dotnet.exe", [@"C:\app\host.dll", "--urls", "http://127.0.0.1:0"]);
        await Assert.That(muxer).IsEquivalentTo([@"C:\app\host.dll", "--urls", "http://127.0.0.1:0"], CollectionOrdering.Matching);

        await Assert.That(FurionHostLifecycle.BuildRelaunchArguments(@"C:\app\host.exe", [@"C:\app\host.dll"])).IsEmpty();
        await Assert.That(FurionHostLifecycle.BuildRelaunchArguments(@"C:\Program Files\dotnet\dotnet.exe", [@"C:\app\host.dll"])).IsEquivalentTo([@"C:\app\host.dll"], CollectionOrdering.Matching);
        await Assert.That(FurionHostLifecycle.BuildRelaunchArguments(@"C:\app\host.exe", [])).IsEmpty();
    }

    /// <summary>
    /// 验证拉起器三类异常都被捕获为失败原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartSelfCore_LauncherThrows_CapturesFailureReason(CancellationToken cancellationToken)
    {
        var invalid = new FakeProcessControl { Start = _ => throw new InvalidOperationException("invalid") };
        var invalidResult = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], invalid, null, null, cancellationToken);
        await Assert.That(invalidResult.Success).IsFalse();
        await Assert.That(invalidResult.FailureReason).IsEqualTo("invalid");

        var win32 = new FakeProcessControl { Start = _ => throw new Win32Exception(2, "win32") };
        var win32Result = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], win32, null, null, cancellationToken);
        await Assert.That(win32Result.Success).IsFalse();
        await Assert.That(win32Result.FailureReason).Contains("win32");

        var unsupported = new FakeProcessControl { Start = _ => throw new NotSupportedException("unsupported") };
        var unsupportedResult = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], unsupported, null, null, cancellationToken);
        await Assert.That(unsupportedResult.Success).IsFalse();
        await Assert.That(unsupportedResult.FailureReason).IsEqualTo("unsupported");
    }

    /// <summary>
    /// 验证拉起成功后请求停机且不强制退出进程
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_Success_StopsWithoutHardExit(CancellationToken cancellationToken)
    {
        var exitCalls = 0;
        var control = new FakeProcessControl
        {
            Start = _ => true,
            StopDelay = TimeSpan.Zero,
            ExitAction = _ => Interlocked.Increment(ref exitCalls)
        };
        var lifetime = new FakeHostApplicationLifetime();
        var restarter = new FurionHostLifecycle(lifetime, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance, null, control);
        var result = await restarter.RestartAsync(cancellationToken);
        await Assert.That(result.Restarted).IsTrue();
        await Assert.That(result.FailureReason).IsNull();
        await Assert.That(lifetime.StopCalls).IsEqualTo(1);
        await Assert.That(exitCalls).IsEqualTo(0)
            .Because("restart must let every ApplicationStopped callback run instead of hard-exiting the process.");
    }

    /// <summary>
    /// 重启不提前强制退出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_DoesNotHardExitBeforeOtherApplicationStoppedCallbacks(CancellationToken cancellationToken)
    {
        var exitCalls = 0;
        var callbackRan = false;
        var control = new FakeProcessControl
        {
            Start = _ => true,
            StopDelay = TimeSpan.Zero,
            ExitAction = _ => Interlocked.Increment(ref exitCalls)
        };
        var lifetime = new FakeHostApplicationLifetime();
        using var registration = lifetime.ApplicationStopped.Register(() => callbackRan = true);
        var restarter = new FurionHostLifecycle(lifetime, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance, null, control);

        var result = await restarter.RestartAsync(cancellationToken);

        await Assert.That(result.Restarted).IsTrue();
        await Assert.That(callbackRan).IsTrue();
        await Assert.That(exitCalls).IsEqualTo(0)
            .Because("another ApplicationStopped callback must run without a hard exit cutting the callback chain short.");
    }

    /// <summary>
    /// 验证新实例未就绪时返回失败且不停旧实例
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_StartFailure_KeepsOldInstance(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl { Start = _ => false };
        var lifetime = new FakeHostApplicationLifetime();
        var restarter = new FurionHostLifecycle(lifetime, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance, null, control);

        var result = await restarter.RestartAsync(cancellationToken);

        await Assert.That(result.Restarted).IsFalse();
        await Assert.That(lifetime.StopCalls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证停机延迟为正时先等待再停机
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_PositiveStopDelay_DelaysBeforeStop(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl
        {
            Start = _ => true,
            StopDelay = TimeSpan.FromMilliseconds(1)
        };
        var lifetime = new FakeHostApplicationLifetime();
        var restarter = new FurionHostLifecycle(lifetime, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance, null, control);
        var result = await restarter.RestartAsync(cancellationToken);
        await Assert.That(result.Restarted).IsTrue();
        await TestWait.WaitUntilAsync(() => lifetime.StopCalls == 1, TimeSpan.FromSeconds(5), cancellationToken);
    }

    /// <summary>
    /// 验证停机延迟期间取消时放弃停机并保持运行
    /// </summary>
    [Test]
    public async Task RestartAsync_StopCanceled_KeepsHostRunning()
    {
        var control = new FakeProcessControl { Start = _ => true, StopDelay = TimeSpan.FromMilliseconds(200) };
        using var cts = new CancellationTokenSource();
        var lifetime = new FakeHostApplicationLifetime();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        using var subscription = bus.Subscribe<FurionHostRestartingEvent>((_, _) =>
        {
            cts.Cancel();
            return Task.CompletedTask;
        });
        var clock = new FakeTimeProvider();
        var restarter = new FurionHostLifecycle(lifetime, bus, NullLogger<FurionHostLifecycle>.Instance, clock, control);
        var result = await restarter.RestartAsync(cts.Token);
        await Assert.That(result.Restarted).IsTrue();
        await Assert.That(lifetime.StopCalls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证发布事件取消时异常向上传播且重入标记复位
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_PublishCanceled_PropagatesAndResets(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var bus = new BlockingBus();
        var restarter = new FurionHostLifecycle(new FakeHostApplicationLifetime(), bus, NullLogger<FurionHostLifecycle>.Instance, null, control);
        await Assert.That(async () => await restarter.RestartAsync(cts.Token)).Throws<OperationCanceledException>();

        bus.Release();
        var second = await restarter.RestartAsync(cancellationToken);
        await Assert.That(second.Restarted).IsFalse();
    }

    /// <summary>
    /// 重启进行中再次请求如实返回进行中结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_AlreadyInProgress_ReturnsInProgress(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl();
        var bus = new BlockingBus();
        var restarter = new FurionHostLifecycle(new FakeHostApplicationLifetime(), bus, NullLogger<FurionHostLifecycle>.Instance, null, control);
        var first = restarter.RestartAsync(cancellationToken);
        var second = await restarter.RestartAsync(cancellationToken);
        await Assert.That(second.Restarted).IsFalse();
        await Assert.That(second.FailureReason).Contains("already in progress");
        bus.Release();
        var firstResult = await first;
        await Assert.That(firstResult.Restarted).IsFalse();
    }

    /// <summary>
    /// 验证等待毫秒数的解析与上限钳制
    /// </summary>
    [Test]
    public async Task ResolveRestartWaitMilliseconds_ParsesAndClamps()
    {
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitMilliseconds(_ => null)).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitMilliseconds(_ => "abc")).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitMilliseconds(_ => "0")).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitMilliseconds(_ => "-5")).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitMilliseconds(_ => "100")).IsEqualTo(100);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitMilliseconds(_ => "99999999")).IsEqualTo(FurionHostLifecycle.MaxWaitMilliseconds);
    }

    /// <summary>
    /// 验证新实例等待预算覆盖插件停机上限
    /// </summary>
    [Test]
    public async Task RestartWaitBudget_CoversShutdownTimeout()
    {
        var shutdown = TimeSpan.FromSeconds(15);

        var budget = FurionHostLifecycle.ResolveRestartWaitBudget(FurionHostLifecycle.DefaultWaitMilliseconds, shutdown);

        await Assert.That(budget).IsEqualTo((int)shutdown.TotalMilliseconds + FurionHostLifecycle.RestartWaitBufferMilliseconds);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitBudget(0, shutdown)).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitBudget(30000, TimeSpan.FromSeconds(2))).IsEqualTo(30000);
        await Assert.That(FurionHostLifecycle.ResolveRestartWaitBudget(100, TimeSpan.FromSeconds(2))).IsEqualTo(FurionHostLifecycle.DefaultWaitMilliseconds);
    }

    /// <summary>
    /// 验证抬高预算后能等到慢停机的旧实例退出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WaitForProcessExit_ShutdownBudget_CoversSlowStop(CancellationToken cancellationToken)
    {
        var budget = FurionHostLifecycle.ResolveRestartWaitBudget(FurionHostLifecycle.DefaultWaitMilliseconds, TimeSpan.FromSeconds(1));
        var stopwatch = Stopwatch.StartNew();

        var exited = FurionHostLifecycle.WaitForProcessExit(999999, budget, _ => stopwatch.ElapsedMilliseconds < 800, cancellationToken);

        await Assert.That(exited).IsTrue();
        await Assert.That(stopwatch.ElapsedMilliseconds).IsGreaterThanOrEqualTo(700);
    }

    /// <summary>
    /// 验证只引用契约包的插件可订阅宿主重启事件
    /// </summary>
    /// <remarks>
    /// 事件住在插件唯一依赖的契约程序集，任意插件可经 <see cref="IFurionEventBus" /> 订阅。
    /// 只有大脑能发布，标记为 <see cref="IFurionHostOnlyEvent" />。
    /// 发布时机在尝试拉起新实例之前，拉起失败不回滚，订阅方按尝试重启理解。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartingEvent_IsSubscribableByPluginReferencingOnlyAbstractions(CancellationToken cancellationToken)
    {
        var eventType = typeof(FurionHostRestartingEvent);

        await Assert.That(eventType.Assembly.GetName().Name).IsEqualTo("Furion.Abstractions")
            .Because("a plugin that references only Furion.Abstractions must be able to subscribe to the host restarting event.");
        await Assert.That(eventType.IsPublic).IsTrue();
        await Assert.That(typeof(IFurionHostOnlyEvent).IsAssignableFrom(eventType)).IsTrue();

        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var received = new List<FurionHostRestartingEvent>();
        using var subscription = bus.Subscribe<FurionHostRestartingEvent>((payload, _) =>
        {
            received.Add(payload);
            return Task.CompletedTask;
        });
        var restarter = new FurionHostLifecycle(new FakeHostApplicationLifetime(), bus, NullLogger<FurionHostLifecycle>.Instance, null, new FakeProcessControl());

        var result = await restarter.RestartAsync(cancellationToken);

        await Assert.That(result.Restarted).IsFalse();
        await Assert.That(received).HasSingleItem().Because("the restarting event is published before the launch attempt and is not rolled back when the attempt fails.");
        await Assert.That(received[0].RequestedBy).IsEqualTo("managed");
    }

    /// <summary>
    /// 验证启动信号前取消会终止子进程并抛出
    /// </summary>
    /// <remarks>
    /// 启动信号前取消时不回调旧实例，新子进程被终止。
    /// 子进程经注入的启动委托替换为假件，不拉起真实长进程。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartAsync_CanceledWhileWaitingForLaunch_KillsChildAndPropagates(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var child = new FakeChildProcess();
        var control = new FurionSystemHostProcessControl(null, _ => child);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var launched = 0;

        var exception = (await Assert.That(async () => await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => launched++, null, cts.Token)).Throws<OperationCanceledException>())!;

        await Assert.That(exception).IsNotNull();
        await Assert.That(launched).IsEqualTo(0).Because("cancellation before the launch signal must not schedule the old instance to stop.");
        await Assert.That(child.KillCalls).IsEqualTo(1).Because("the cancelled launch wait must terminate the new child process before propagating cancellation.");
        await Assert.That(child.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证就绪信号前取消保留子进程并清理信号文件
    /// </summary>
    /// <remarks>
    /// 准备信号后旧实例已调度停机，取消只能停止调用方等待，不能杀掉新实例。
    /// 子进程经注入的启动委托替换为假件，就绪信号文件由回调代写。
    /// </remarks>
    [Test]
    public async Task TryStartAsync_CanceledWhileWaitingForReadiness_KeepsChildAndCompletes()
    {
        var child = new FakeChildProcess();
        var readinessFile = string.Empty;
        var control = new FurionSystemHostProcessControl(null, startInfo =>
        {
            File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable]!, "furion");
            File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartPreparedFileEnvironmentVariable]!, "furion");
            readinessFile = startInfo.Environment[FurionHostLifecycle.RestartReadyFileEnvironmentVariable]!;
            return child;
        });
        using var cts = new CancellationTokenSource();
        var launched = 0;

        var (success, failureReason) = await control.TryStartAsync(
            new ProcessStartInfo("fake-host"),
            () =>
            {
                launched++;
                cts.Cancel();
                File.WriteAllText(readinessFile, "furion");
            },
            null,
            cts.Token);

        await Assert.That(success).IsTrue();
        await Assert.That(failureReason).IsNull();
        await Assert.That(launched).IsEqualTo(1).Because("the old instance is stopped only after the launch signal.");
        await Assert.That(child.KillCalls).IsEqualTo(0).Because("cancellation after the old instance is scheduled to stop must not kill the new child.");
        await Assert.That(child.Disposed).IsTrue();
        await Assert.That(File.Exists(readinessFile)).IsFalse().Because("restart signal files are cleaned up after the wait.");
    }

    /// <summary>
    /// 验证启动信号后、准备信号前退出时不停旧实例
    /// </summary>
    /// <remarks>
    /// 新实例写出准备信号后安排旧实例停机。
    /// </remarks>
    [Test]
    public async Task TryStartAsync_LaunchedThenExitedBeforePrepared_DoesNotScheduleOldStop()
    {
        var child = new FakeChildProcess();
        var control = new FurionSystemHostProcessControl(null, startInfo =>
        {
            File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable]!, "furion");
            child.HasExited = true;
            return child;
        });
        var launched = 0;

        var (success, failureReason) = await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => launched++, null, CancellationToken.None);

        await Assert.That(success).IsFalse();
        await Assert.That(launched).IsEqualTo(0).Because("the old instance must keep serving until the new instance signals preparedness.");
        await Assert.That(failureReason).Contains("preparedness");
    }

    /// <summary>
    /// 验证拉起前已取消，不创建子进程
    /// </summary>
    [Test]
    public async Task TryStartAsync_PreCanceledToken_DoesNotStartChild()
    {
        var child = new FakeChildProcess();
        var started = 0;
        var control = new FurionSystemHostProcessControl(null, _ =>
        {
            started++;
            return child;
        });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await control.TryStartAsync(new ProcessStartInfo("fake-host"), null, null, cts.Token)).Throws<OperationCanceledException>();

        await Assert.That(started).IsEqualTo(0).Because("an already cancelled token must not leave a newly spawned child process behind.");
        await Assert.That(child.KillCalls).IsEqualTo(0);
    }

    /// <summary>
    /// 验证启动与就绪信号到达后成功且不终止子进程
    /// </summary>
    [Test]
    public async Task TryStartAsync_BothSignalsArrive_SucceedsWithoutKillingChild()
    {
        var child = new FakeChildProcess();
        var control = new FurionSystemHostProcessControl(null, startInfo =>
        {
            File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable]!, "furion");
            File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartPreparedFileEnvironmentVariable]!, "furion");
            File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartReadyFileEnvironmentVariable]!, "furion");
            return child;
        });
        var launched = 0;

        var (success, failureReason) = await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => launched++, null, CancellationToken.None);

        await Assert.That(success).IsTrue();
        await Assert.That(failureReason).IsNull();
        await Assert.That(launched).IsEqualTo(1);
        await Assert.That(child.KillCalls).IsEqualTo(0).Because("a ready child process is handed over to the new host instance and must not be terminated.");
        await Assert.That(child.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证正常启动没有旧实例可等，不阻塞
    /// </summary>
    [Test]
    public async Task WaitForPreviousInstanceRelease_NoRestartMarker_ReturnsImmediately()
    {
        var elapsed = Stopwatch.StartNew();
        var noMarker = FurionHostLifecycle.WaitForPreviousInstanceRelease(0, CancellationToken.None);
        var noParent = FurionHostLifecycle.WaitForPreviousInstanceRelease(FurionHostLifecycle.DefaultWaitMilliseconds, 0, CancellationToken.None);
        elapsed.Stop();

        await Assert.That(noMarker).IsTrue();
        await Assert.That(noParent).IsTrue();
        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(1)).Because("a normal startup has no previous instance and must not block on the restart wait.");
    }

    /// <summary>
    /// 验证旧实例一退出就继续，不等满等待上限
    /// </summary>
    [Test]
    public async Task WaitForProcessExit_ParentExits_ReturnsBeforeLimit()
    {
        var probes = 0;
        var elapsed = Stopwatch.StartNew();
        var exited = FurionHostLifecycle.WaitForProcessExit(4242, FurionHostLifecycle.MaxWaitMilliseconds, _ => ++probes < 3, CancellationToken.None);
        elapsed.Stop();

        await Assert.That(exited).IsTrue();
        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(10)).Because("the wait must be driven by the parent exit probe, not by sleeping the full wait limit.");
    }

    /// <summary>
    /// 验证旧实例在等待上限内不退出时等待有界返回假
    /// </summary>
    [Test]
    public async Task WaitForProcessExit_ParentNeverExits_IsBounded()
    {
        var elapsed = Stopwatch.StartNew();
        var exited = FurionHostLifecycle.WaitForProcessExit(4242, 250, _ => true, CancellationToken.None);
        elapsed.Stop();

        await Assert.That(exited).IsFalse();
        await Assert.That(elapsed.Elapsed).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(200));
        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// 验证等待旧实例退出期间取消立即中止
    /// </summary>
    [Test]
    public async Task WaitForProcessExit_Canceled_ThrowsPromptly()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var elapsed = Stopwatch.StartNew();

        await Assert.That(() => FurionHostLifecycle.WaitForProcessExit(4242, FurionHostLifecycle.MaxWaitMilliseconds, _ => true, cts.Token)).ThrowsExactly<OperationCanceledException>();

        elapsed.Stop();
        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(5)).Because("the wait must observe cancellation instead of blocking to its upper bound.");
    }

    /// <summary>
    /// 验证真实进程存活时等待到上限返回假
    /// </summary>
    [Test]
    public async Task WaitForPreviousInstanceRelease_CurrentProcessAlive_IsBounded()
    {
        var elapsed = Stopwatch.StartNew();
        var released = FurionHostLifecycle.WaitForPreviousInstanceRelease(250, Environment.ProcessId, CancellationToken.None);
        elapsed.Stop();

        await Assert.That(released).IsFalse();
        await Assert.That(elapsed.Elapsed).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(200));
        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// 验证真实进程不存在时立即返回已退出
    /// </summary>
    [Test]
    public async Task WaitForPreviousInstanceRelease_MissingProcess_ReturnsImmediately()
    {
        var elapsed = Stopwatch.StartNew();
        var released = FurionHostLifecycle.WaitForPreviousInstanceRelease(FurionHostLifecycle.DefaultWaitMilliseconds, int.MaxValue, CancellationToken.None);
        elapsed.Stop();

        await Assert.That(released).IsTrue();
        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(5)).Because("a missing previous instance must not make the new instance wait.");
    }

    /// <summary>
    /// 验证旧实例进程号只接受正整数
    /// </summary>
    [Test]
    public async Task ResolveRestartParentProcessId_AcceptsOnlyPositiveIntegers()
    {
        await Assert.That(FurionHostLifecycle.ResolveRestartParentProcessId(_ => null)).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartParentProcessId(_ => "abc")).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartParentProcessId(_ => "0")).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartParentProcessId(_ => "-3")).IsEqualTo(0);
        await Assert.That(FurionHostLifecycle.ResolveRestartParentProcessId(_ => "1234")).IsEqualTo(1234);
    }

    /// <summary>
    /// 宿主进程控制假件
    /// </summary>
    /// <remarks>
    /// 拉起委托默认返回失败，退出委托默认无动作，测试按需替换。
    /// </remarks>
    private sealed class FakeProcessControl : IFurionHostProcessControl
    {
        /// <summary>
        /// 拉起委托，默认返回失败
        /// </summary>
        public Func<ProcessStartInfo, bool> Start { get; set; } = _ => false;

        /// <summary>
        /// 退出委托，默认无动作
        /// </summary>
        public Action<int> ExitAction { get; set; } = _ => { };

        /// <inheritdoc />
        public TimeSpan StopDelay { get; set; }

        /// <summary>
        /// 拉起后是否按就绪失败返回
        /// </summary>
        public bool FailAfterLaunched { get; set; }

        /// <summary>
        /// 拉起后抛出的异常，为空时不抛
        /// </summary>
        public Exception? ThrowAfterLaunched { get; set; }

        /// <inheritdoc />
        public Task<(bool Success, string? FailureReason)> TryStartAsync(ProcessStartInfo startInfo, Action? onLaunched = null, FurionHostLifecycleOptions? lifecycleOptions = null, CancellationToken cancellationToken = default)
        {
            var started = Start(startInfo);
            if (started)
            {
                onLaunched?.Invoke();
                if (ThrowAfterLaunched is not null)
                {
                    throw ThrowAfterLaunched;
                }

                if (FailAfterLaunched)
                {
                    return Task.FromResult((false, (string?)"The new instance did not report readiness."));
                }
            }

            return Task.FromResult((started, (string?)null));
        }

        /// <inheritdoc />
        public void Exit(int exitCode) => ExitAction(exitCode);
    }

    /// <summary>
    /// 宿主应用生命周期假件
    /// </summary>
    /// <remarks>
    /// 实现 <see cref="IHostApplicationLifetime" />，三个取消令牌由内部信号源手动触发。
    /// 停机调用累加次数并依次触发停机中与已停机令牌。
    /// </remarks>
    private sealed class FakeHostApplicationLifetime : IHostApplicationLifetime
    {
        /// <summary>
        /// 启动信号源
        /// </summary>
        private readonly CancellationTokenSource _started = new();

        /// <summary>
        /// 停机中信号源
        /// </summary>
        private readonly CancellationTokenSource _stopping = new();

        /// <summary>
        /// 已停机信号源
        /// </summary>
        private readonly CancellationTokenSource _stopped = new();

        /// <inheritdoc />
        public CancellationToken ApplicationStarted => _started.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => _stopping.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => _stopped.Token;

        /// <summary>
        /// 停机调用次数
        /// </summary>
        public int StopCalls { get; private set; }

        /// <inheritdoc />
        public void StopApplication()
        {
            StopCalls++;
            _stopping.Cancel();
            _stopped.Cancel();
        }
    }

    /// <summary>
    /// 发布被阻塞的事件总线假件
    /// </summary>
    /// <remarks>
    /// 实现事件总线契约，发布一直挂起直到测试放行。
    /// 订阅与定向发布抛出 <see cref="NotSupportedException" />。
    /// </remarks>
    private sealed class BlockingBus : TestEventBusBase
    {
        /// <summary>
        /// 放行信号
        /// </summary>
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        protected override IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler) => throw new NotSupportedException();

        /// <inheritdoc />
        public override async Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
        {
            _ = payload;
            await _release.Task.WaitAsync(cancellationToken);
        }

        /// <inheritdoc />
        public override Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <summary>
        /// 释放阻塞的发布
        /// </summary>
        public void Release() => _release.TrySetResult();
    }

    /// <summary>
    /// 新实例子进程假件
    /// </summary>
    /// <remarks>
    /// 记录终止与释放次数，供取消路径断言子进程不留存。
    /// 只替换子进程句柄，不拉起真实进程。
    /// </remarks>
    private sealed class FakeChildProcess : IFurionHostChildProcess
    {
        /// <inheritdoc />
        public int Id => 4242;

        /// <inheritdoc />
        public bool HasExited { get; set; }

        /// <inheritdoc />
        public int ExitCode => 0;

        /// <summary>
        /// 终止次数
        /// </summary>
        public int KillCalls { get; private set; }

        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public void Kill() => KillCalls++;

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }

    /// <summary>
    /// 验证就绪超时后保留仍可能启动的新进程，不终止它
    /// </summary>
    [Test]
    public async Task TryStartAsync_ReadinessTimeout_LeavesChildRunning()
    {
        var child = new FakeChildProcess();
        var control = new FurionSystemHostProcessControl(
            null,
            startInfo =>
            {
                File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable]!, "furion");
                File.WriteAllText(startInfo.Environment[FurionHostLifecycle.RestartPreparedFileEnvironmentVariable]!, "furion");
                return child;
            });
        var options = new FurionHostLifecycleOptions
        {
            LaunchTimeout = TimeSpan.FromSeconds(1),
            PreparedTimeout = TimeSpan.FromSeconds(1),
            ReadinessTimeout = TimeSpan.FromMilliseconds(50)
        };

        var (success, failureReason) = await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => { }, options);

        await Assert.That(success).IsFalse();
        await Assert.That(failureReason).Contains("readiness");
        await Assert.That(child.KillCalls).IsEqualTo(0).Because("a slow but alive replacement must not be killed after the old host already committed to stopping.");
        await Assert.That(child.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证新实例继承控制台且不重定向输出
    /// </summary>
    [Test]
    public async Task TryStartSelfCore_InheritsConsoleOutput()
    {
        ProcessStartInfo? captured = null;
        var control = new FakeProcessControl
        {
            Start = startInfo =>
            {
                captured = startInfo;
                return true;
            }
        };

        var result = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], control, null);

        await Assert.That(result.Success).IsTrue();
        await Assert.That(captured).IsNotNull();
        await Assert.That(captured!.CreateNoWindow).IsFalse().Because("the replacement must keep a visible console when the host owns one.");
        await Assert.That(captured.StartDetached).IsFalse().Because("the replacement must stay attached so the console survives and logs remain visible.");
        await Assert.That(captured.RedirectStandardOutput).IsFalse().Because("redirecting stdout hides native host and plugin logs.");
        await Assert.That(captured.RedirectStandardError).IsFalse().Because("redirecting stderr hides native host and plugin errors.");
        await Assert.That(captured.StandardOutputHandle).IsNull().Because("inheriting stdout keeps native host and plugin logs on the console.");
        await Assert.That(captured.StandardErrorHandle).IsNull().Because("inheriting stderr keeps native host and plugin errors on the console.");
        await Assert.That(captured.Environment.ContainsKey("FURION_RESTART_LOG_FILE")).IsFalse().Because("no restart log file may replace the inherited console.");
    }

    /// <summary>
    /// 验证自定义生命周期预算写入子进程等待环境变量
    /// </summary>
    [Test]
    public async Task TryStartSelfCore_CustomOptions_WritesShutdownWaitToChild()
    {
        ProcessStartInfo? captured = null;
        var control = new FakeProcessControl
        {
            Start = startInfo =>
            {
                captured = startInfo;
                return true;
            }
        };
        var options = new FurionHostLifecycleOptions { ShutdownWaitTimeout = TimeSpan.FromSeconds(321) };

        var result = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], control, null, options);

        await Assert.That(result.Success).IsTrue();
        await Assert.That(captured).IsNotNull();
        await Assert.That(captured.Environment[FurionDefaults.RestartWaitVariable]).IsEqualTo("321000");
    }
}
