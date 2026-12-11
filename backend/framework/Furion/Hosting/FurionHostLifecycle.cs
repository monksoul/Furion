// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel;
using System.Globalization;

namespace Furion.Hosting;

/// <summary>
/// 受管重启与优雅停机的生命周期实现
/// </summary>
/// <remarks>
/// 重启时启动新实例，并在准备信号后停止当前实例，准备信号前失败不停止当前实例。
/// 启动、准备、就绪与旧实例退出等待由 <c>Furion:HostLifecycle</c> 配置节控制。
/// 同一时间只允许一次重启或停机，取消令牌只在发布重启事件与启动、准备等待阶段生效。
/// </remarks>
internal sealed class FurionHostLifecycle : IFurionHostLifecycle
{
    /// <summary>
    /// 新实例等待旧实例退出的默认时长
    /// </summary>
    /// <remarks>
    /// 默认 5000 毫秒。
    /// </remarks>
    internal const int DefaultWaitMilliseconds = 5000;

    /// <summary>
    /// 新实例等待旧实例退出的时长上限
    /// </summary>
    /// <remarks>
    /// 值为 600000 毫秒，即 10 分钟。
    /// </remarks>
    internal const int MaxWaitMilliseconds = 600000;

    /// <summary>
    /// 新实例等待旧实例退出时的缓冲毫秒数
    /// </summary>
    /// <remarks>
    /// 在插件停机上限之外再留出 2000 毫秒。
    /// </remarks>
    internal const int RestartWaitBufferMilliseconds = 2000;

    /// <summary>
    /// 新实例启动信号文件环境变量名
    /// </summary>
    /// <remarks>
    /// 新实例写出本文件表示新进程已进入启动阶段。
    /// </remarks>
    internal const string RestartLaunchedFileEnvironmentVariable = "FURION_RESTART_LAUNCHED_FILE";

    /// <summary>
    /// 新实例就绪信号文件环境变量名
    /// </summary>
    /// <remarks>
    /// 新实例写出本文件表示应用已启动。
    /// </remarks>
    internal const string RestartReadyFileEnvironmentVariable = "FURION_RESTART_READY_FILE";

    /// <summary>
    /// 新实例准备信号文件环境变量名
    /// </summary>
    /// <remarks>
    /// 新实例写出本文件表示旧实例可以停止。
    /// </remarks>
    internal const string RestartPreparedFileEnvironmentVariable = "FURION_RESTART_PREPARED_FILE";

    /// <summary>
    /// 旧实例进程号环境变量名
    /// </summary>
    internal const string RestartParentProcessIdEnvironmentVariable = "FURION_RESTART_PARENT_PID";

    /// <summary>
    /// 旧实例退出探测间隔，50 毫秒
    /// </summary>
    private const int RestartParentExitPollMilliseconds = 50;

    /// <summary>
    /// 宿主进程控制
    /// </summary>
    private readonly IFurionHostProcessControl _processControl;

    /// <summary>
    /// 宿主应用生命周期
    /// </summary>
    private readonly IHostApplicationLifetime _lifetime;

    /// <summary>
    /// 事件总线
    /// </summary>
    private readonly IFurionEventBus _eventBus;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionHostLifecycle> _logger;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 宿主生命周期选项
    /// </summary>
    private readonly FurionHostLifecycleOptions _hostLifecycleOptions;

    /// <summary>
    /// 重启或停机已开始的标记
    /// </summary>
    private int _stopping;

    /// <summary>
    /// 交接已提交的标记
    /// </summary>
    private int _handoverCommitted;

    /// <summary>
    /// 初始化宿主受管生命周期实现
    /// </summary>
    /// <param name="lifetime">宿主应用生命周期</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，空时使用系统时钟</param>
    /// <param name="processControl">宿主进程控制，空时使用系统实现</param>
    /// <param name="options">大脑选项，空时使用默认生命周期预算</param>
    /// <exception cref="ArgumentNullException">生命周期、事件总线或日志记录器为空时抛出</exception>
    public FurionHostLifecycle(IHostApplicationLifetime lifetime, IFurionEventBus eventBus, ILogger<FurionHostLifecycle> logger, TimeProvider? timeProvider = null, IFurionHostProcessControl? processControl = null, FurionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lifetime);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(logger);
        _lifetime = lifetime;
        _eventBus = eventBus;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _processControl = processControl ?? new FurionSystemHostProcessControl(logger);
        _hostLifecycleOptions = options?.HostLifecycle ?? new FurionHostLifecycleOptions();
    }

    /// <inheritdoc />
    /// <remarks>
    /// 交接提交后的失败通过返回结果的 <see cref="FurionRestartResult.HandoverCommitted" /> 表达，不抛出。
    /// </remarks>
    /// <exception cref="OperationCanceledException">发布重启事件或交接提交前的启动、准备等待取消时抛出</exception>
    public async Task<FurionRestartResult> RestartAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _stopping, 1) == 1)
        {
            return new FurionRestartResult(false, "A managed restart is already in progress.")
            {
                HandoverCommitted = Volatile.Read(ref _handoverCommitted) == 1,
                Code = FurionDefaults.HostRestartInProgressCode
            };
        }

        var handoverCommitted = false;
        try
        {
            await _eventBus.PublishAsync(new FurionHostRestartingEvent(_timeProvider.GetUtcNow(), "managed"), cancellationToken);
            var (started, failureReason) = await TryStartSelfAsync(() =>
            {
                handoverCommitted = true;
                Volatile.Write(ref _handoverCommitted, 1);
                ScheduleStop();
            }, cancellationToken).ConfigureAwait(false);
            if (!started)
            {
                if (handoverCommitted)
                {
                    _logger.LogError(
                        "Managed restart handover committed but the new instance readiness was not confirmed; the current instance stops and the restart must not be retried: {Reason}",
                        failureReason);
                    return new FurionRestartResult(false, failureReason)
                    {
                        HandoverCommitted = true,
                        Code = FurionDefaults.HostRestartHandoverCommittedCode
                    };
                }

                Interlocked.Exchange(ref _stopping, 0);
                _logger.LogError("Managed restart aborted before handover: {Reason}", failureReason);
                return new FurionRestartResult(false, failureReason) { Code = FurionDefaults.HostRestartFailedCode };
            }

            _logger.LogInformation("Managed restart initiated; the new instance reported readiness and the current instance stops.");
            return new FurionRestartResult(true, null) { HandoverCommitted = true };
        }
        catch (Exception exception)
        {
            if (!handoverCommitted)
            {
                Interlocked.Exchange(ref _stopping, 0);
                throw;
            }

            _logger.LogError(
                exception,
                "Managed restart handover committed but readiness was not confirmed; the current instance stops and the restart must not be retried.");
            return new FurionRestartResult(false, "Managed restart handover committed but readiness was not confirmed: " + exception.Message)
            {
                HandoverCommitted = true,
                Code = FurionDefaults.HostRestartHandoverCommittedCode
            };
        }
    }

    /// <summary>
    /// 调度延迟停机
    /// </summary>
    private void ScheduleStop()
    {
        _ = ObserveStopAsync();
    }

    /// <summary>
    /// 观察延迟停机结果，失败时强制退出进程
    /// </summary>
    private async Task ObserveStopAsync()
    {
        try
        {
            await StopAfterDelayAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Managed stop failed after the operation already reported success; forcing process exit to finish the restart.");
            _processControl.Exit(1);
        }
    }

    /// <summary>
    /// 等待停机延迟后请求宿主停止
    /// </summary>
    private async Task StopAfterDelayAsync()
    {
        if (_processControl.StopDelay > TimeSpan.Zero)
        {
            await Task.Delay(_processControl.StopDelay, _timeProvider).ConfigureAwait(false);
        }

        _lifetime.StopApplication();
    }

    /// <summary>
    /// 启动新实例并等待就绪
    /// </summary>
    /// <param name="onLaunched">新进程写出准备信号后执行的回调</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>启动结果与失败原因</returns>
    private Task<(bool Success, string? FailureReason)> TryStartSelfAsync(Action onLaunched, CancellationToken cancellationToken)
    {
        var processPath = Environment.ProcessPath;
        return TryStartSelfCoreAsync(processPath, BuildRelaunchArguments(processPath, Environment.GetCommandLineArgs()), _processControl, onLaunched, _hostLifecycleOptions, cancellationToken);
    }

    /// <summary>
    /// 构造新实例启动参数
    /// </summary>
    /// <remarks>
    /// apphost 启动时剥离首个参数，dotnet muxer 直跑时保留首个参数。
    /// </remarks>
    /// <param name="processPath">当前进程可执行文件路径</param>
    /// <param name="commandLineArgs">当前进程命令行参数，首参为托管入口程序集路径</param>
    /// <returns>新实例启动参数</returns>
    /// <exception cref="ArgumentNullException">命令行参数为空时抛出</exception>
    internal static string[] BuildRelaunchArguments(string? processPath, string[] commandLineArgs)
    {
        ArgumentNullException.ThrowIfNull(commandLineArgs);
        if (commandLineArgs.Length == 0)
        {
            return [];
        }

        return IsAppHostProcess(processPath, commandLineArgs[0])
            ? commandLineArgs[1..]
            : [.. commandLineArgs];
    }

    /// <summary>
    /// 判断进程是否由同名 apphost 启动
    /// </summary>
    /// <param name="processPath">当前进程可执行文件路径</param>
    /// <param name="entryAssemblyPath">托管入口程序集路径</param>
    /// <returns>由同名宿主启动返回真，否则返回假</returns>
    private static bool IsAppHostProcess(string? processPath, string entryAssemblyPath)
    {
        if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(entryAssemblyPath))
        {
            return false;
        }

        return string.Equals(
            Path.GetFileNameWithoutExtension(processPath),
            Path.GetFileNameWithoutExtension(entryAssemblyPath),
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 拉起新实例
    /// </summary>
    /// <remarks>
    /// 新实例继承当前控制台，不重定向标准输出与标准错误。
    /// </remarks>
    /// <param name="processPath">当前进程可执行文件路径</param>
    /// <param name="arguments">完整启动参数</param>
    /// <param name="processControl">宿主进程控制</param>
    /// <param name="onLaunched">新进程写出准备信号后执行的回调，空时跳过</param>
    /// <param name="lifecycleOptions">宿主生命周期等待预算，空时使用默认值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>启动结果与失败原因</returns>
    /// <exception cref="ArgumentNullException">进程控制为空时抛出</exception>
    /// <exception cref="OperationCanceledException">启动与准备阶段取消时抛出</exception>
    internal static async Task<(bool Success, string? FailureReason)> TryStartSelfCoreAsync(string? processPath, string[] arguments, IFurionHostProcessControl processControl, Action? onLaunched, FurionHostLifecycleOptions? lifecycleOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(processControl);
        if (string.IsNullOrWhiteSpace(processPath))
        {
            return (false, "The current process path is unavailable, so a new instance cannot be launched.");
        }

        var options = lifecycleOptions ?? new FurionHostLifecycleOptions();
        var startInfo = new ProcessStartInfo
        {
            FileName = processPath,
            WorkingDirectory = Environment.CurrentDirectory,
            UseShellExecute = false,
            CreateNoWindow = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var shutdownWaitMilliseconds = (int)Math.Clamp(
            Math.Ceiling(options.ShutdownWaitTimeout.TotalMilliseconds),
            1,
            MaxWaitMilliseconds);
        startInfo.Environment[FurionDefaults.RestartWaitVariable] = shutdownWaitMilliseconds.ToString(CultureInfo.InvariantCulture);
        startInfo.Environment[RestartParentProcessIdEnvironmentVariable] = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        try
        {
            return await processControl.TryStartAsync(startInfo, onLaunched, options, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>
    /// 按插件停机上限抬高新实例的等待预算
    /// </summary>
    /// <param name="waitMilliseconds">环境变量给出的等待毫秒数，非正数表示不是受管重启</param>
    /// <param name="shutdownTimeout">插件停机上限</param>
    /// <returns>实际等待毫秒数，普通启动返回零</returns>
    internal static int ResolveRestartWaitBudget(int waitMilliseconds, TimeSpan shutdownTimeout)
    {
        if (waitMilliseconds <= 0)
        {
            return 0;
        }

        var shutdownBudget = (int)Math.Ceiling(shutdownTimeout.TotalMilliseconds) + RestartWaitBufferMilliseconds;
        return Math.Max(Math.Max(waitMilliseconds, DefaultWaitMilliseconds), shutdownBudget);
    }

    /// <summary>
    /// 解析自重启等待毫秒数
    /// </summary>
    /// <param name="getter">环境变量读取器</param>
    /// <returns>等待毫秒数，未携带标记或值非法时为零</returns>
    internal static int ResolveRestartWaitMilliseconds(Func<string, string?> getter)
    {
        var raw = getter(FurionDefaults.RestartWaitVariable);
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds) || milliseconds <= 0)
        {
            return 0;
        }

        return Math.Min(milliseconds, MaxWaitMilliseconds);
    }

    /// <summary>
    /// 等待旧实例退出并释放端口
    /// </summary>
    /// <remarks>
    /// 只有受管重启拉起的新实例才等待，其余情况立即返回。
    /// </remarks>
    /// <param name="waitMilliseconds">等待上限毫秒数</param>
    /// <param name="cancellationToken">取消令牌，宿主停机时中止等待</param>
    /// <returns>已退出或无需等待返回真，超时返回假</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    internal static bool WaitForPreviousInstanceRelease(int waitMilliseconds, CancellationToken cancellationToken)
    {
        if (waitMilliseconds <= 0)
        {
            return true;
        }

        var parentProcessId = ResolveRestartParentProcessId(Environment.GetEnvironmentVariable);
        return WaitForPreviousInstanceRelease(waitMilliseconds, parentProcessId, cancellationToken);
    }

    /// <summary>
    /// 按已知旧实例进程号等待旧实例退出
    /// </summary>
    /// <param name="waitMilliseconds">等待上限毫秒数</param>
    /// <param name="parentProcessId">旧实例进程号，非正数表示没有旧实例</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已退出或无需等待返回真，超时返回假</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    internal static bool WaitForPreviousInstanceRelease(int waitMilliseconds, int parentProcessId, CancellationToken cancellationToken)
    {
        if (waitMilliseconds <= 0 || parentProcessId <= 0)
        {
            return true;
        }

        return WaitForProcessExit(parentProcessId, waitMilliseconds, isAlive: null, cancellationToken);
    }

    /// <summary>
    /// 探测旧实例进程号
    /// </summary>
    /// <param name="getter">环境变量读取器</param>
    /// <returns>旧实例进程号，无效时为零</returns>
    /// <exception cref="ArgumentNullException">环境变量读取器为空时抛出</exception>
    internal static int ResolveRestartParentProcessId(Func<string, string?> getter)
    {
        ArgumentNullException.ThrowIfNull(getter);
        var raw = getter(RestartParentProcessIdEnvironmentVariable);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parentProcessId) && parentProcessId > 0
            ? parentProcessId
            : 0;
    }

    /// <summary>
    /// 同步等待指定进程退出，有上限且可取消
    /// </summary>
    /// <param name="processId">进程号</param>
    /// <param name="waitMilliseconds">等待上限毫秒数</param>
    /// <param name="isAlive">存活探测委托，空时探测真实进程</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>进程已退出返回真，等待超时返回假</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    internal static bool WaitForProcessExit(int processId, int waitMilliseconds, Func<int, bool>? isAlive, CancellationToken cancellationToken)
    {
        isAlive ??= IsProcessAlive;
        var elapsed = Stopwatch.StartNew();
        while (elapsed.ElapsedMilliseconds < waitMilliseconds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!isAlive(processId))
            {
                return true;
            }

            var remaining = waitMilliseconds - (int)elapsed.ElapsedMilliseconds;
            if (remaining <= 0)
            {
                break;
            }

            if (cancellationToken.WaitHandle.WaitOne(Math.Min(RestartParentExitPollMilliseconds, remaining)))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        return !isAlive(processId);
    }

    /// <summary>
    /// 判断进程是否仍在运行
    /// </summary>
    /// <param name="processId">进程号</param>
    /// <returns>进程存在且未退出返回真</returns>
    private static bool IsProcessAlive(int processId)
    {
        if (!Process.TryGetProcessById(processId, out var process))
        {
            return false;
        }

        using (process)
        {
            try
            {
                return !process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}
