// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Health;

/// <summary>
/// 按固定间隔检查插件健康的后台巡检服务
/// </summary>
/// <remarks>
/// 健康状态变化时发布事件，发布成功后才提交新状态，失败时保留旧状态。
/// 巡检周期设为无限时间跨度就关闭后台巡检。
/// 关闭后台巡检不影响按需查询单个插件的健康。
/// </remarks>
/// <param name="executor">健康检查执行器</param>
/// <param name="options">大脑配置，读取巡检周期</param>
/// <param name="eventBus">事件总线，状态变化时发布事件</param>
/// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
/// <param name="logger">日志记录器，空时使用空记录器，默认空</param>
internal sealed class FurionPluginHealthMonitorWorker(
    FurionPluginHealthCheckExecutor executor,
    FurionOptions options,
    IFurionEventBus eventBus,
    TimeProvider? timeProvider = null,
    ILogger<FurionPluginHealthMonitorWorker>? logger = null) : BackgroundService
{
    /// <summary>
    /// 健康状态指标标签名
    /// </summary>
    private const string StatusTag = "status";

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginHealthMonitorWorker> _logger = logger ?? NullLogger<FurionPluginHealthMonitorWorker>.Instance;

    /// <summary>
    /// 各插件最近一次健康状态
    /// </summary>
    private readonly ConcurrentDictionary<string, HealthStatus> _states = new(StringComparer.Ordinal);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.PluginHost.HealthCheckPeriod == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(options.PluginHost.HealthCheckPeriod, _timeProvider, stoppingToken).ConfigureAwait(false);
                await ScanAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Plugin health monitoring iteration failed; the next iteration continues.");
            }
        }
    }

    /// <summary>
    /// 执行一次全量健康巡检，状态变化时发布事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task ScanAsync(CancellationToken cancellationToken = default)
    {
        var reports = await executor.EvaluateAllAsync(cancellationToken).ConfigureAwait(false);
        var current = reports.ToDictionary(static report => report.PluginId, static report => report.Report.Status, StringComparer.Ordinal);

        foreach (var pluginId in _states.Keys.Where(id => !current.ContainsKey(id)).ToArray())
        {
            if (_states.TryRemove(pluginId, out var previous))
            {
                AdjustCounter(previous, -1);
            }
        }

        foreach (var (pluginId, status) in current)
        {
            if (_states.TryGetValue(pluginId, out var previous))
            {
                if (previous == status)
                {
                    continue;
                }

                if (!await TryPublishChangedAsync(pluginId, previous, status, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                _states[pluginId] = status;
                AdjustCounter(previous, -1);
                AdjustCounter(status, 1);
            }
            else
            {
                _states[pluginId] = status;
                AdjustCounter(status, 1);
            }
        }
    }

    /// <summary>
    /// 发布插件健康变化事件
    /// </summary>
    /// <remarks>
    /// 发布失败时保留原状态并计入失败指标。
    /// 发布方取消时异常继续向上抛。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="previous">原健康状态</param>
    /// <param name="current">当前健康状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发布成功返回真</returns>
    private async Task<bool> TryPublishChangedAsync(string pluginId, HealthStatus previous, HealthStatus current,
        CancellationToken cancellationToken)
    {
        try
        {
            await eventBus.PublishAsync(new FurionPluginHealthChangedEvent(pluginId, previous, current), cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            FurionMetrics.PluginHealthChangedPublishFailures.Add(1);
            _logger.LogWarning(exception,
                "Publishing the health change event of plugin {PluginId} failed; the previous state is kept and the next iteration retries.",
                pluginId);
            return false;
        }
    }

    /// <summary>
    /// 调整按状态聚合的健康插件指标
    /// </summary>
    /// <param name="status">健康状态</param>
    /// <param name="delta">增减量</param>
    private static void AdjustCounter(HealthStatus status, int delta)
    {
        FurionMetrics.PluginHealth.Add(delta, new KeyValuePair<string, object?>(StatusTag, ToStatusName(status)));
    }

    /// <summary>
    /// 转换健康状态为指标标签值
    /// </summary>
    /// <param name="status">健康状态</param>
    /// <returns>小写状态名</returns>
    private static string ToStatusName(HealthStatus status) => status.ToString().ToLowerInvariant();
}
