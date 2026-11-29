// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 待清理目录周期清扫服务
/// </summary>
/// <remarks>
/// 卸载时删不掉的残留目录按间隔重试删除。
/// 达到尝试上限后标记放弃，需要人工删除残留目录。
/// </remarks>
internal sealed class FurionPendingCleanupSweeper : BackgroundService
{
    /// <summary>
    /// 清扫间隔
    /// </summary>
    private readonly TimeSpan _interval;

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPendingCleanupSweeper> _logger;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化周期清扫服务
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="options">大脑配置</param>
    /// <param name="interval">清扫间隔，默认空表示用大脑配置值</param>
    /// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
    /// <exception cref="ArgumentNullException">注册中心、日志记录器或配置为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">间隔非正数时抛出</exception>
    public FurionPendingCleanupSweeper(IFurionPluginRegistry registry, ILogger<FurionPendingCleanupSweeper> logger, FurionOptions options, TimeSpan? interval = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(options);
        var effective = interval ?? options.PluginHost.PendingCleanupSweepInterval;
        if (effective <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "Interval must be positive.");
        }

        _interval = effective;
        _registry = registry;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 每个间隔清扫一次，异常只记日志，下个间隔重试。
    /// 停机取消时正常退出。
    /// </remarks>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await Task.Delay(_interval, _timeProvider, stoppingToken).ConfigureAwait(false);
                if (_registry is FurionPluginRegistry periodicSweep)
                {
                    await periodicSweep.SweepPendingCleanupPeriodicAsync(stoppingToken).ConfigureAwait(false);
                }
                else
                {
                    await ((IFurionPluginRegistryLifecycle)_registry).SweepPendingCleanupAsync(stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Periodic cleanup sweep failed; it will be retried on the next interval.");
            }
        }
    }
}
