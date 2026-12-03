// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel;

namespace Furion.Hosting;

/// <summary>
/// 宿主进程控制的操作系统实现
/// </summary>
/// <remarks>
/// 启动真实进程并退出当前进程。
/// </remarks>
internal sealed class FurionSystemHostProcessControl : IFurionHostProcessControl
{
    /// <summary>
    /// 重启交接文件名前缀
    /// </summary>
    private const string RestartHandoffFilePrefix = "furion-restart-";

    /// <summary>
    /// 停机延迟，500 毫秒
    /// </summary>
    private static readonly TimeSpan s_defaultStopDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// 信号文件轮询间隔，单位毫秒
    /// </summary>
    private const int ReadinessPollMilliseconds = 50;

    /// <summary>
    /// 日志记录器，空时静默
    /// </summary>
    private readonly ILogger? _logger;

    /// <summary>
    /// 新实例子进程启动委托
    /// </summary>
    private readonly Func<ProcessStartInfo, IFurionHostChildProcess?> _startProcess;

    /// <summary>
    /// 初始化宿主进程控制
    /// </summary>
    /// <param name="logger">日志记录器，空时静默</param>
    public FurionSystemHostProcessControl(ILogger? logger = null)
        : this(logger, static startInfo => FurionHostChildProcess.Start(startInfo))
    {
    }

    /// <summary>
    /// 初始化宿主进程控制并替换新实例子进程
    /// </summary>
    /// <remarks>
    /// 只供测试注入假子进程，生产代码使用默认实现。
    /// </remarks>
    /// <param name="logger">日志记录器，空时静默</param>
    /// <param name="startProcess">新实例子进程启动委托</param>
    /// <exception cref="ArgumentNullException">启动委托为空时抛出</exception>
    internal FurionSystemHostProcessControl(ILogger? logger, Func<ProcessStartInfo, IFurionHostChildProcess?> startProcess)
    {
        ArgumentNullException.ThrowIfNull(startProcess);
        _logger = logger;
        _startProcess = startProcess;
    }

    /// <inheritdoc />
    public TimeSpan StopDelay => s_defaultStopDelay;

    /// <inheritdoc />
    /// <remarks>
    /// 启动回调在新实例写出准备信号后调用。
    /// 准备信号前失败不停旧实例，准备后失败不可回滚。
    /// 就绪超时保留新进程与日志，使其可在旧实例释放端口后继续启动。
    /// </remarks>
    /// <exception cref="ArgumentNullException">启动信息为空时抛出</exception>
    /// <exception cref="OperationCanceledException">取消时抛出，已启动的新进程先终止</exception>
    [ExcludeFromCodeCoverage]
    public async Task<(bool Success, string? FailureReason)> TryStartAsync(ProcessStartInfo startInfo, Action? onLaunched = null, FurionHostLifecycleOptions? lifecycleOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        cancellationToken.ThrowIfCancellationRequested();
        var options = lifecycleOptions ?? new FurionHostLifecycleOptions();
        var token = Guid.NewGuid().ToString("N");
        var launchedFile = Path.Combine(Path.GetTempPath(), RestartHandoffFilePrefix + token + ".launched");
        var preparedFile = Path.Combine(Path.GetTempPath(), RestartHandoffFilePrefix + token + ".prepared");
        var readinessFile = Path.Combine(Path.GetTempPath(), RestartHandoffFilePrefix + token + ".ready");
        TryDelete(launchedFile);
        TryDelete(preparedFile);
        TryDelete(readinessFile);
        startInfo.Environment[FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable] = launchedFile;
        startInfo.Environment[FurionHostLifecycle.RestartPreparedFileEnvironmentVariable] = preparedFile;
        startInfo.Environment[FurionHostLifecycle.RestartReadyFileEnvironmentVariable] = readinessFile;

        IFurionHostChildProcess? process = null;
        var launchTimeoutMilliseconds = ToMilliseconds(options.LaunchTimeout);
        var preparedTimeoutMilliseconds = ToMilliseconds(options.PreparedTimeout);
        var readyTimeoutMilliseconds = ToMilliseconds(options.ReadinessTimeout);
        try
        {
            process = _startProcess(startInfo);
            if (process is null)
            {
                return (false, "The operating system did not start the new host process.");
            }

            var launched = await WaitForSignalAsync(process, launchedFile, launchTimeoutMilliseconds, "launch", cancellationToken).ConfigureAwait(false);
            if (!launched.Success)
            {
                TryKill(process);
                return (false, launched.FailureReason);
            }

            var prepared = await WaitForSignalAsync(process, preparedFile, preparedTimeoutMilliseconds, "preparedness", cancellationToken).ConfigureAwait(false);
            if (!prepared.Success)
            {
                _logger?.LogWarning("The new host process signaled launch but did not report preparedness; the current instance keeps running because it was never scheduled to stop.");
                TryKill(process);
                return (false, prepared.FailureReason);
            }

            onLaunched?.Invoke();

            var ready = await WaitForSignalAsync(process, readinessFile, readyTimeoutMilliseconds, "readiness", CancellationToken.None).ConfigureAwait(false);
            if (!ready.Success)
            {
                _ = startInfo.Environment.TryGetValue(FurionHostLifecycle.RestartLogFileEnvironmentVariable, out var restartLogFile);
                _logger?.LogWarning(
                    "The new host process reported preparedness but not readiness within {Timeout} ms; the current instance is already scheduled to stop. The new process is left running at {LogFile} so it can finish binding after the old instance releases the port.",
                    readyTimeoutMilliseconds,
                    restartLogFile);
                return (false, ready.FailureReason);
            }

            return (true, null);
        }
        catch (OperationCanceledException)
        {
            if (process is not null)
            {
                TryKill(process);
            }

            throw;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            TryKill(process);
            _logger?.LogWarning(exception, "The new host process could not be started; the current instance keeps serving traffic.");
            return (false, "The new host process could not be started: " + exception.Message);
        }
        finally
        {
            process?.Dispose();
            TryDelete(launchedFile);
            TryDelete(preparedFile);
            TryDelete(readinessFile);
        }
    }

    /// <summary>
    /// 把超时转为毫秒并夹取到有效范围
    /// </summary>
    /// <param name="timeout">超时</param>
    /// <returns>不小于 1 的毫秒数</returns>
    private static int ToMilliseconds(TimeSpan timeout) =>
        (int)Math.Clamp(Math.Ceiling(timeout.TotalMilliseconds), 1, int.MaxValue);

    /// <summary>
    /// 等待新实例写出指定信号文件
    /// </summary>
    /// <param name="process">新实例进程</param>
    /// <param name="signalFile">信号文件路径</param>
    /// <param name="timeoutMilliseconds">等待上限毫秒数</param>
    /// <param name="signalName">信号名，出现在失败原因中</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>等待结果与失败原因</returns>
    private static async Task<(bool Success, string? FailureReason)> WaitForSignalAsync(IFurionHostChildProcess process, string signalFile, int timeoutMilliseconds, string signalName, CancellationToken cancellationToken)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.ElapsedMilliseconds < timeoutMilliseconds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(signalFile))
            {
                return (true, null);
            }

            if (process.HasExited)
            {
                return (false, $"The new host process exited before signaling {signalName} with code {process.ExitCode}.");
            }

            var remaining = timeoutMilliseconds - (int)elapsed.ElapsedMilliseconds;
            await Task.Delay(Math.Min(ReadinessPollMilliseconds, Math.Max(1, remaining)), cancellationToken).ConfigureAwait(false);
        }

        return (false, $"The new host process did not signal {signalName} within {timeoutMilliseconds} ms.");
    }

    /// <inheritdoc />
    [ExcludeFromCodeCoverage]
    public void Exit(int exitCode) => Environment.Exit(exitCode);

    /// <summary>
    /// 终止未就绪的新实例
    /// </summary>
    /// <remarks>
    /// 整棵进程树一起终止，新实例拉起的子进程一并结束。
    /// 进程已退出或终止失败时只记调试日志，不抛出。
    /// </remarks>
    /// <param name="process">新实例进程，空时无动作</param>
    private void TryKill(IFurionHostChildProcess? process)
    {
        if (process is null)
        {
            return;
        }

        try
        {
            process.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            _logger?.LogDebug(ex, "Failed to terminate the new host process {ProcessId}; it may already have exited.", process.Id);
        }
    }

    /// <summary>
    /// 删除信号文件并忽略失败
    /// </summary>
    /// <param name="path">信号文件路径</param>
    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogDebug(ex, "Failed to delete the restart signal file {Path}.", path);
        }
    }
}

/// <summary>
/// 新实例子进程句柄
/// </summary>
internal interface IFurionHostChildProcess : IDisposable
{
    /// <summary>
    /// 进程号
    /// </summary>
    int Id { get; }

    /// <summary>
    /// 进程是否已退出
    /// </summary>
    bool HasExited { get; }

    /// <summary>
    /// 进程退出码
    /// </summary>
    int ExitCode { get; }

    /// <summary>
    /// 终止进程及其整棵子进程树
    /// </summary>
    void Kill();
}

/// <summary>
/// 真实的新实例子进程句柄
/// </summary>
/// <param name="process">操作系统进程</param>
internal sealed class FurionHostChildProcess(Process process) : IFurionHostChildProcess
{
    /// <summary>
    /// 启动新实例子进程
    /// </summary>
    /// <param name="startInfo">新实例启动信息</param>
    /// <returns>子进程句柄，操作系统未启动进程时为空</returns>
    /// <exception cref="ArgumentNullException">启动信息为空时抛出</exception>
    /// <exception cref="Win32Exception">进程无法启动时抛出</exception>
    public static IFurionHostChildProcess? Start(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        return Process.Start(startInfo) is { } process ? new FurionHostChildProcess(process) : null;
    }

    /// <inheritdoc />
    public int Id => process.Id;

    /// <inheritdoc />
    public bool HasExited => process.HasExited;

    /// <inheritdoc />
    public int ExitCode => process.ExitCode;

    /// <inheritdoc />
    public void Kill() => process.Kill(entireProcessTree: true);

    /// <inheritdoc />
    public void Dispose() => process.Dispose();
}
