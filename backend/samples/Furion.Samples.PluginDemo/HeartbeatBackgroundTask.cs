// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 心跳后台服务
/// </summary>
/// <remarks>
/// 每秒累加一次心跳，随停止令牌退出。
/// </remarks>
public sealed class HeartbeatBackgroundTask : BackgroundService
{
    /// <summary>
    /// 每 5 次心跳记录一条日志
    /// </summary>
    private const int LogInterval = 5;

    /// <summary>
    /// 插件日志记录器
    /// </summary>
    private readonly ILogger<HeartbeatBackgroundTask> _logger;

    /// <summary>
    /// 心跳定时器
    /// </summary>
    private PeriodicTimer? _timer;

    /// <summary>
    /// 初始化心跳后台服务
    /// </summary>
    /// <param name="logger">插件日志记录器，日志可归因到本插件</param>
    public HeartbeatBackgroundTask(ILogger<HeartbeatBackgroundTask> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Heartbeat background task started, ticking once per second.");
        _timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await _timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                var heartbeats = DemoState.TickHeartbeat();
                if (heartbeats % LogInterval == 0)
                {
                    _logger.LogDebug("Heartbeat background task executed {Heartbeats} times.", heartbeats);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _timer?.Dispose();
        base.Dispose();
    }
}
