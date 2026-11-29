// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 受管重启信号宿主与信号写出入口
/// </summary>
/// <remarks>
/// 环境变量未给出信号文件路径时不执行操作。
/// </remarks>
/// <param name="lifetime">应用生命周期</param>
/// <param name="logger">日志记录器</param>
internal sealed class FurionRestartReadinessHost(IHostApplicationLifetime lifetime, ILogger<FurionRestartReadinessHost> logger) : IHostedService
{
    /// <summary>
    /// 就绪事件登记句柄
    /// </summary>
    private CancellationTokenRegistration _registration;

    /// <summary>
    /// 在绑定端口之前写出启动信号
    /// </summary>
    /// <remarks>
    /// 写入或权限失败只记录警告，其余异常照常抛出。
    /// </remarks>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    public static void SignalLaunched(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        var launchedFile = Environment.GetEnvironmentVariable(FurionHostLifecycle.RestartLaunchedFileEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(launchedFile))
        {
            TryWriteSignal(launchedFile, logger);
        }
    }

    /// <summary>
    /// 写出准备信号
    /// </summary>
    /// <remarks>
    /// 写入或权限失败只记录警告，其余异常照常抛出。
    /// </remarks>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    public static void SignalPrepared(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        var preparedFile = Environment.GetEnvironmentVariable(FurionHostLifecycle.RestartPreparedFileEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(preparedFile))
        {
            TryWriteSignal(preparedFile, logger);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 就绪信号在应用启动后写出。
    /// </remarks>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var readinessFile = Environment.GetEnvironmentVariable(FurionHostLifecycle.RestartReadyFileEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(readinessFile))
        {
            return Task.CompletedTask;
        }

        _registration = lifetime.ApplicationStarted.Register(() => TryWriteSignal(readinessFile, logger));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 写出重启信号文件
    /// </summary>
    /// <param name="path">信号文件路径</param>
    /// <param name="logger">日志记录器</param>
    private static void TryWriteSignal(string path, ILogger logger)
    {
        try
        {
            File.WriteAllText(path, "furion");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to write the restart signal to {Path}.", path);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _registration.Dispose();
        return Task.CompletedTask;
    }
}
