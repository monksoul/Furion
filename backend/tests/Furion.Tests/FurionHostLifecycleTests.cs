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
    /// 空生命周期抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullLifetime_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionHostLifecycle(null!, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("lifetime");
    }

    /// <summary>
    /// 空事件总线抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullBus_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionHostLifecycle(new FakeHostApplicationLifetime(), null!, NullLogger<FurionHostLifecycle>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("eventBus");
    }

    /// <summary>
    /// 空日志记录器抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionHostLifecycle(new FakeHostApplicationLifetime(), new FurionEventBus(NullLogger<FurionEventBus>.Instance), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 拉起失败时返回假、宿主保持运行且事件已发布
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
    }

    /// <summary>
    /// 进程路径缺失时如实返回失败原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartSelfCore_BlankProcessPath_FailsHonestly(CancellationToken cancellationToken)
    {
        var control = new FakeProcessControl();
        var blank = await FurionHostLifecycle.TryStartSelfCoreAsync(null, [], control, null, cancellationToken);
        await Assert.That(blank.Success).IsFalse();
        await Assert.That(blank.FailureReason).Contains("unavailable");
        var whitespace = await FurionHostLifecycle.TryStartSelfCoreAsync(" ", [], control, null, cancellationToken);
        await Assert.That(whitespace.Success).IsFalse();
        await Assert.That(whitespace.FailureReason).Contains("unavailable");
    }

    /// <summary>
    /// 拉起成功时还原参数并携带端口释放等待环境变量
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
        var result = await FurionHostLifecycle.TryStartSelfCoreAsync(@"C:\app\host.exe", ["--urls", "http://127.0.0.1:0"], control, null, cancellationToken);
        await Assert.That(result.Success).IsTrue();
        await Assert.That(result.FailureReason).IsNull();
        await Assert.That(captured).IsNotNull();
        await Assert.That(captured.FileName).IsEqualTo(@"C:\app\host.exe");
        await Assert.That([.. captured.ArgumentList]).IsEquivalentTo(["--urls", "http://127.0.0.1:0"], CollectionOrdering.Matching);
        await Assert.That(captured.UseShellExecute).IsFalse();
        await Assert.That(captured.StartDetached).IsFalse().Because("Detaching the child on Windows drops the console window after the old instance exits.");
        await Assert.That(captured.Environment[FurionHostLifecycle.RestartParentProcessIdEnvironmentVariable]).IsEqualTo(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        await Assert.That(captured.Environment[FurionDefaults.RestartWaitVariable]).IsEqualTo(FurionHostLifecycle.DefaultWaitMilliseconds.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 用宿主可执行文件启动时去掉入口程序集参数，用 dotnet 启动时保留为第一个参数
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
    /// 拉起器抛出三类异常时均如实捕获为失败原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryStartSelfCore_LauncherThrows_CapturesFailureReason(CancellationToken cancellationToken)
    {
        var invalid = new FakeProcessControl { Start = _ => throw new InvalidOperationException("invalid") };
        var invalidResult = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], invalid, null, cancellationToken);
        await Assert.That(invalidResult.Success).IsFalse();
        await Assert.That(invalidResult.FailureReason).IsEqualTo("invalid");

        var win32 = new FakeProcessControl { Start = _ => throw new Win32Exception(2, "win32") };
        var win32Result = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], win32, null, cancellationToken);
        await Assert.That(win32Result.Success).IsFalse();
        await Assert.That(win32Result.FailureReason).Contains("win32");

        var unsupported = new FakeProcessControl { Start = _ => throw new NotSupportedException("unsupported") };
        var unsupportedResult = await FurionHostLifecycle.TryStartSelfCoreAsync("host", [], unsupported, null, cancellationToken);
        await Assert.That(unsupportedResult.Success).IsFalse();
        await Assert.That(unsupportedResult.FailureReason).IsEqualTo("unsupported");
    }

    /// <summary>
    /// 拉起成功后延迟停机并退出进程
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_Success_StopsAndExits(CancellationToken cancellationToken)
    {
        var exitCode = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var control = new FakeProcessControl
        {
            Start = _ => true,
            StopDelay = TimeSpan.Zero,
            ExitAction = code => exitCode.TrySetResult(code)
        };
        var lifetime = new FakeHostApplicationLifetime();
        var restarter = new FurionHostLifecycle(lifetime, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance, null, control);
        var result = await restarter.RestartAsync(cancellationToken);
        await Assert.That(result.Restarted).IsTrue();
        await Assert.That(result.FailureReason).IsNull();
        var code = await exitCode.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(code).IsEqualTo(0);
        await Assert.That(lifetime.StopCalls).IsEqualTo(1);
    }

    /// <summary>
    /// 新实例未就绪时返回失败并保留旧实例继续运行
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
    /// 停机延迟为正时先等待再停机
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestartAsync_PositiveStopDelay_DelaysBeforeStop(CancellationToken cancellationToken)
    {
        var exitCode = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var control = new FakeProcessControl
        {
            Start = _ => true,
            StopDelay = TimeSpan.FromMilliseconds(1),
            ExitAction = code => exitCode.TrySetResult(code)
        };
        var lifetime = new FakeHostApplicationLifetime();
        var restarter = new FurionHostLifecycle(lifetime, new FurionEventBus(NullLogger<FurionEventBus>.Instance), NullLogger<FurionHostLifecycle>.Instance, null, control);
        var result = await restarter.RestartAsync(cancellationToken);
        await Assert.That(result.Restarted).IsTrue();
        await exitCode.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(lifetime.StopCalls).IsEqualTo(1);
    }

    /// <summary>
    /// 停机延迟期间取消时放弃停机并保持运行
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
    /// 发布事件取消时异常向上传播且重入标记复位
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
    /// 验证自重启等待毫秒数覆盖缺失、非法、非正、正常与超上限几种输入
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
    /// 验证按停机上限抬高的预算足以等到慢停机的旧实例退出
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
    /// 只引用契约包的插件也能订阅宿主即将重启事件
    /// </summary>
    /// <remarks>
    /// 事件描述宿主状态，不属于宿主实现面，类型必须住在插件唯一依赖的契约程序集。
    /// 事件允许任意插件经 IFurionEventBus 订阅，只有大脑能发布，标记为 IFurionHostOnlyEvent。
    /// 发布时机在尝试拉起新实例之前。拉起失败不回滚已发出的事件，订阅方须按「尝试重启」理解。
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
    /// 等待启动信号时取消，终止新子进程、不回调旧实例并按取消语义抛出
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

        var exception = (await Assert.That(async () => await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => launched++, cts.Token)).Throws<OperationCanceledException>())!;

        await Assert.That(exception).IsNotNull();
        await Assert.That(launched).IsEqualTo(0).Because("cancellation before the launch signal must not schedule the old instance to stop.");
        await Assert.That(child.KillCalls).IsEqualTo(1).Because("the cancelled launch wait must terminate the new child process before propagating cancellation.");
        await Assert.That(child.Disposed).IsTrue();
    }

    /// <summary>
    /// 等待就绪信号时取消，不终止已调度停机的旧实例子进程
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
            cts.Token);

        await Assert.That(success).IsTrue();
        await Assert.That(failureReason).IsNull();
        await Assert.That(launched).IsEqualTo(1).Because("the old instance is stopped only after the launch signal.");
        await Assert.That(child.KillCalls).IsEqualTo(0).Because("cancellation after the old instance is scheduled to stop must not kill the new child.");
        await Assert.That(child.Disposed).IsTrue();
        await Assert.That(File.Exists(readinessFile)).IsFalse().Because("restart signal files are cleaned up after the wait.");
    }

    /// <summary>
    /// 启动信号后、准备信号前退出时不停旧实例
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

        var (success, failureReason) = await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => launched++, CancellationToken.None);

        await Assert.That(success).IsFalse();
        await Assert.That(launched).IsEqualTo(0).Because("the old instance must keep serving until the new instance signals preparedness.");
        await Assert.That(failureReason).Contains("preparedness");
    }

    /// <summary>
    /// 拉起前已取消，不创建子进程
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

        await Assert.That(async () => await control.TryStartAsync(new ProcessStartInfo("fake-host"), null, cts.Token)).Throws<OperationCanceledException>();

        await Assert.That(started).IsEqualTo(0).Because("an already cancelled token must not leave a newly spawned child process behind.");
        await Assert.That(child.KillCalls).IsEqualTo(0);
    }

    /// <summary>
    /// 启动信号与就绪信号都到达时成功返回且不终止子进程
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

        var (success, failureReason) = await control.TryStartAsync(new ProcessStartInfo("fake-host"), () => launched++, CancellationToken.None);

        await Assert.That(success).IsTrue();
        await Assert.That(failureReason).IsNull();
        await Assert.That(launched).IsEqualTo(1);
        await Assert.That(child.KillCalls).IsEqualTo(0).Because("a ready child process is handed over to the new host instance and must not be terminated.");
        await Assert.That(child.Disposed).IsTrue();
    }

    /// <summary>
    /// 正常启动没有旧实例可等，不阻塞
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
    /// 旧实例一退出就继续，不等满等待上限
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
    /// 旧实例在等待上限内不退出时等待有界返回假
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
    /// 等待旧实例退出期间取消立即中止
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
    /// 真实进程探测，当前进程仍在运行时等待到上限才返回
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
    /// 真实进程探测，进程号不存在时立即返回已退出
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
    /// 旧实例进程号只接受正整数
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
    /// 实现宿主进程控制契约，重启与退出改走可替换委托。
    /// TryStartAsync 委托默认返回失败，Exit 委托默认无动作，测试中按需替换。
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

        /// <inheritdoc />
        public Task<(bool Success, string? FailureReason)> TryStartAsync(ProcessStartInfo startInfo, Action? onLaunched = null, CancellationToken cancellationToken = default)
        {
            var started = Start(startInfo);
            if (started)
            {
                onLaunched?.Invoke();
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
    /// 实现 IHostApplicationLifetime，三个取消令牌由内部信号源手动触发。
    /// StopApplication 累加调用数并依次触发停机中与已停机令牌。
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
    /// 实现事件总线契约，PublishAsync 一直挂起直到调用 Release。
    /// 订阅与定向发布抛 NotSupportedException，验证停机时在途发布的等待。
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
}
