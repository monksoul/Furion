// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime.ExternalProcess;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Health;

/// <summary>
/// 运行插件健康检查的执行器
/// </summary>
/// <remarks>
/// 单个检查项有超时上限，抛错或超时只记为不健康。
/// 同一插件只允许一个自检执行，已有自检在跑时按跳过处理。
/// 放弃的自检达到上限后插件被隔离，不再启动新检查。
/// </remarks>
internal sealed class FurionPluginHealthCheckExecutor
{
    /// <summary>
    /// 插件标识标签前缀
    /// </summary>
    private const string PluginTagPrefix = "plugin:";

    /// <summary>
    /// 进程型插件内置检查项名
    /// </summary>
    private const string ProcessKernelCheckName = "kernel-process";

    /// <summary>
    /// 进程内插件内置检查项名
    /// </summary>
    private const string WatchdogKernelCheckName = "kernel-watchdog";

    /// <summary>
    /// 聚合健康检查的默认总预算
    /// </summary>
    internal static readonly TimeSpan DefaultAggregateBudget = TimeSpan.FromSeconds(12);

    /// <summary>
    /// 超预算未完成插件的说明条目名
    /// </summary>
    internal const string BudgetEntryName = "aggregate-budget";

    /// <summary>
    /// 按插件串行的自检求值门
    /// </summary>
    /// <remarks>
    /// 同一插件的检查项串行执行，插件作者不必自己加锁。
    /// </remarks>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _checkGates = new(StringComparer.Ordinal);

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 插件健康检查注册表
    /// </summary>
    private readonly FurionPluginHealthCheckRegistry _checks;

    /// <summary>
    /// 外部进程宿主，为空时进程检查按降级上报
    /// </summary>
    private readonly FurionExternalProcessHost? _processHost;

    /// <summary>
    /// 看门狗观测存储，为空时跳过卡死守卫检查
    /// </summary>
    private readonly IFurionWatchdogMonitorStore? _watchdog;

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginHealthCheckExecutor> _logger;

    /// <summary>
    /// 聚合健康检查的总预算
    /// </summary>
    private readonly TimeSpan _aggregateBudget;

    /// <summary>
    /// 初始化健康检查执行器
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="checks">插件健康检查注册表</param>
    /// <param name="options">大脑配置</param>
    /// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
    /// <param name="logger">日志记录器，空时使用空记录器，默认空</param>
    /// <param name="processHost">外部进程宿主，空时进程检查按降级上报，默认空</param>
    /// <param name="watchdog">看门狗观测存储，空时跳过卡死守卫检查，默认空</param>
    /// <param name="aggregateBudget">聚合总预算，默认 12 秒</param>
    /// <exception cref="ArgumentNullException">插件注册中心、检查注册表或大脑配置为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">聚合总预算不是正数时抛出</exception>
    public FurionPluginHealthCheckExecutor(IFurionPluginRegistry registry, FurionPluginHealthCheckRegistry checks,
        FurionOptions options, TimeProvider? timeProvider = null,
        ILogger<FurionPluginHealthCheckExecutor>? logger = null, FurionExternalProcessHost? processHost = null,
        IFurionWatchdogMonitorStore? watchdog = null, TimeSpan? aggregateBudget = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(options);
        _registry = registry;
        _checks = checks;
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<FurionPluginHealthCheckExecutor>.Instance;
        _processHost = processHost;
        _watchdog = watchdog;
        _aggregateBudget = aggregateBudget ?? DefaultAggregateBudget;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_aggregateBudget, TimeSpan.Zero);
    }

    /// <summary>
    /// 评估全部运行中插件
    /// </summary>
    /// <remarks>
    /// 超过聚合总预算仍未完成的插件返回降级占位报告，报告不完整。
    /// 取消令牌触发时返回已完成的部分报告，不抛出取消异常。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各运行插件健康报告，按插件标识排序</returns>
    public async Task<IReadOnlyList<FurionPluginHealthReport>> EvaluateAllAsync(
        CancellationToken cancellationToken = default)
    {
        var active = _registry.Running
            .Where(record => record.State is FurionPluginState.Enabled && _registry.IsActive(record.PluginId))
            .ToArray();
        if (active.Length == 0)
        {
            return [];
        }

        var expiredGuardPlugins = SnapshotExpiredGuardPlugins();
        var reports = new FurionPluginHealthReport?[active.Length];
        var maxParallel = Math.Clamp(Environment.ProcessorCount, 4, 16);
        var gate = new SemaphoreSlim(maxParallel);
        using var budgetCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var evaluationToken = budgetCancellation.Token;
        var startedAt = _timeProvider.GetTimestamp();
        var tasks = active.Select(async (record, index) =>
        {
            await gate.WaitAsync(evaluationToken).ConfigureAwait(false);
            try
            {
                reports[index] = await EvaluateRecordAsync(record, expiredGuardPlugins, evaluationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }).ToArray();
        var all = Task.WhenAll(tasks);
        var budget = Task.Delay(_aggregateBudget, _timeProvider, CancellationToken.None);
        var completed = await Task.WhenAny(all, budget).ConfigureAwait(false);
        var budgetExhausted = completed != all;
        await budgetCancellation.CancelAsync().ConfigureAwait(false);
        if (budgetExhausted)
        {
            var elapsed = _timeProvider.GetElapsedTime(startedAt);
            _ = all.ContinueWith(static (task, state) => { _ = task.Exception; ((SemaphoreSlim)state!).Dispose(); }, gate,
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            for (var index = 0; index < reports.Length; index++)
            {
                reports[index] ??= BuildBudgetExhaustedReport(active[index], elapsed);
            }
        }
        else
        {
            gate.Dispose();
        }

        return
        [
            .. reports
                .Where(static report => report is not null)
                .Cast<FurionPluginHealthReport>()
                .OrderBy(static report => report.PluginId, StringComparer.Ordinal)
        ];
    }

    /// <summary>
    /// 评估单个运行插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>健康报告，插件未运行或未启用时为空</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<FurionPluginHealthReport?> EvaluateOneAsync(string pluginId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var record = _registry.FindActive(pluginId);
        if (record?.State is not FurionPluginState.Enabled || !_registry.IsActive(pluginId))
        {
            return null;
        }

        return await EvaluateRecordAsync(record, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 构造超预算未完成插件的降级报告
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="elapsed">已耗时</param>
    /// <returns>降级健康报告</returns>
    private FurionPluginHealthReport BuildBudgetExhaustedReport(FurionPluginRecord record, TimeSpan elapsed)
    {
        var description = $"The plugin health evaluation exceeded the aggregate budget of {_aggregateBudget}; the report is incomplete and marked degraded.";
        var entries = new Dictionary<string, HealthReportEntry>(StringComparer.Ordinal)
        {
            [BudgetEntryName] = new HealthReportEntry(HealthStatus.Degraded, description, elapsed, exception: null, data: null)
        };
        FurionMetrics.PluginHealthCheckEvaluations.Add(1, new KeyValuePair<string, object?>("result", "degraded"));
        return new FurionPluginHealthReport(record.PluginId, _timeProvider.GetUtcNow(), new HealthReport(entries, elapsed));
    }

    /// <summary>
    /// 评估单个插件记录
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="expiredGuardPlugins">已超期守卫的插件标识集合，空表示按插件逐个查询</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件健康报告</returns>
    private async Task<FurionPluginHealthReport> EvaluateRecordAsync(FurionPluginRecord record,
        IReadOnlySet<string>? expiredGuardPlugins, CancellationToken cancellationToken)
    {
        var pluginId = record.PluginId;
        var probes = new List<HealthProbe> { BuildKernelResult(record, expiredGuardPlugins) };
        foreach (var entry in _checks.Snapshot(pluginId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            probes.Add(await RunCheckAsync(pluginId, entry, cancellationToken).ConfigureAwait(false));
        }

        var entries = new Dictionary<string, HealthReportEntry>(probes.Count, StringComparer.Ordinal);
        var totalDuration = TimeSpan.Zero;
        foreach (var probe in probes)
        {
            totalDuration += probe.Duration;
            var data = probe.Data;
            if (probe.Skipped)
            {
                data = new Dictionary<string, object>(probe.Data ?? new Dictionary<string, object>(),
                    StringComparer.Ordinal)
                {
                    [FurionPluginsHealthCheck.SkippedDataKey] = true
                };
            }

            entries[probe.Name] = new HealthReportEntry(
                probe.Status,
                probe.Description,
                probe.Duration,
                exception: null,
                data,
                probe.IsKernel ? [FurionPluginHealthReport.KernelTag] : null);
        }

        var report = new HealthReport(entries, totalDuration);
        FurionMetrics.PluginHealthCheckEvaluations.Add(1,
            new KeyValuePair<string, object?>("result", report.Status.ToString().ToLowerInvariant()));
        return new FurionPluginHealthReport(pluginId, _timeProvider.GetUtcNow(), report);
    }

    /// <summary>
    /// 取已超期守卫的插件标识集合
    /// </summary>
    /// <returns>已超期守卫的插件标识集合，无观测存储时为空集</returns>
    private IReadOnlySet<string> SnapshotExpiredGuardPlugins()
    {
        if (_watchdog is null)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var now = _timeProvider.GetUtcNow();
        var plugins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var guard in _watchdog.GetGuards(null))
        {
            if (guard.DeadlineUtc < now)
            {
                plugins.Add(guard.PluginId);
            }
        }

        return plugins;
    }

    /// <summary>
    /// 构造大脑内置信号检查结果
    /// </summary>
    /// <remarks>
    /// 未装配进程宿主时进程检查按降级上报。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="expiredGuardPlugins">已超期守卫的插件标识集合，空表示按插件逐个查询</param>
    /// <returns>内置检查项结果</returns>
    private HealthProbe BuildKernelResult(FurionPluginRecord record, IReadOnlySet<string>? expiredGuardPlugins)
    {
        if (record.Manifest.Process is not null)
        {
            if (_processHost is null)
            {
                return new HealthProbe(
                    ProcessKernelCheckName,
                    HealthStatus.Degraded,
                    "The external process host is not available, so the process state cannot be confirmed.",
                    TimeSpan.Zero,
                    IsKernel: true);
            }

            var alive = _processHost.IsRunning(record.PluginId);
            return new HealthProbe(
                ProcessKernelCheckName,
                alive ? HealthStatus.Healthy : HealthStatus.Unhealthy,
                alive ? null : "External process is not running.",
                TimeSpan.Zero,
                IsKernel: true);
        }

        if (FurionInvocationTimeoutQuarantine.IsQuarantined(record.PluginId))
        {
            return new HealthProbe(
                WatchdogKernelCheckName,
                HealthStatus.Unhealthy,
                "The plugin is quarantined because abandoned invocations reached the cap; no new health checks are started until the host restarts.",
                TimeSpan.Zero,
                IsKernel: true);
        }

        var stuck = expiredGuardPlugins?.Contains(record.PluginId) ?? _watchdog?.GetGuards(record.PluginId)
            .Any(guard => guard.DeadlineUtc < _timeProvider.GetUtcNow()) ?? false;
        return new HealthProbe(
            WatchdogKernelCheckName,
            stuck ? HealthStatus.Unhealthy : HealthStatus.Healthy,
            stuck ? "An invocation is running past its watchdog deadline." : null,
            TimeSpan.Zero,
            IsKernel: true);
    }

    /// <summary>
    /// 复制插件提供的检查数据，不保留插件对象
    /// </summary>
    /// <remarks>
    /// 基元、时间与标识类型原样保留，文本截断到 1024 字符。
    /// 其余对象只记类型名。
    /// </remarks>
    /// <param name="data">插件提供的检查数据，可为空</param>
    /// <returns>只含文本、基元、时间与标识类型的副本，无数据时为空</returns>
    private static IReadOnlyDictionary<string, object>? ProjectData(IReadOnlyDictionary<string, object>? data)
    {
        if (data is null || data.Count == 0)
        {
            return null;
        }

        var projected = new Dictionary<string, object>(data.Count, StringComparer.Ordinal);
        foreach (var pair in data)
        {
            projected[pair.Key] = pair.Value switch
            {
                null => string.Empty,
                string text => Truncate(text),
                bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
                    or DateTime or DateTimeOffset or TimeSpan or Guid or Uri => pair.Value,
                _ => pair.Value.GetType().FullName ?? pair.Value.GetType().Name,
            };
        }

        return projected;
    }

    /// <summary>
    /// 截断过长的文本
    /// </summary>
    /// <param name="text">原文</param>
    /// <returns>最长 1024 字符的文本</returns>
    private static string Truncate(string text) => text.Length <= 1024 ? text : text[..1024];

    /// <summary>
    /// 移除插件的健康检查信号量
    /// </summary>
    /// <remarks>
    /// 移除时不释放信号量，否则在飞检查结束释放时会抛 <see cref="ObjectDisposedException" />。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    internal void RemovePlugin(string pluginId) => _checkGates.TryRemove(pluginId, out _);

    /// <summary>
    /// 执行单个插件自检项
    /// </summary>
    /// <remarks>
    /// 插件处于隔离状态时返回不健康说明，不启动检查。
    /// 已有自检在跑时本轮记为跳过。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="entry">检查项登记条目</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>检查项结果，超时或抛错记为不健康</returns>
    private async Task<HealthProbe> RunCheckAsync(string pluginId, FurionPluginHealthCheckRegistry.Entry entry,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (FurionInvocationTimeoutQuarantine.IsQuarantined(pluginId))
        {
            return new HealthProbe(entry.Name, HealthStatus.Unhealthy,
                "The plugin is quarantined because abandoned invocations reached the cap, so this health check was not started until the host restarts.",
                TimeSpan.Zero, IsKernel: false);
        }

        var gate = _checkGates.GetOrAdd(pluginId, static _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(_options.PluginHost.HealthCheckTimeout, cancellationToken).ConfigureAwait(false))
        {
            return new HealthProbe(entry.Name, HealthStatus.Degraded,
                "A previous health check of this plugin is still running; this round was skipped and is excluded from the aggregate status.",
                TimeSpan.Zero, IsKernel: false, Skipped: true);
        }

        var handedOff = false;
        try
        {
            var (probe, abandoned) = await RunCheckCoreAsync(pluginId, entry, onAbandonedSettled: () =>
            {
                FurionPluginWatchdog.ReleaseAbandonedInFlight(pluginId);
                gate.Release();
            }, cancellationToken).ConfigureAwait(false);
            handedOff = abandoned;
            return probe;
        }
        finally
        {
            if (!handedOff)
            {
                gate.Release();
            }
        }
    }

    /// <summary>
    /// 执行单个插件自检项，并发控制由调用方保证
    /// </summary>
    /// <remarks>
    /// 超时放弃的自检计入在途放弃计数，达到上限后插件被隔离。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="entry">检查项登记条目</param>
    /// <param name="onAbandonedSettled">被放弃检查真正结束后的回调</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>检查项结果与本次是否放弃了未结束的检查</returns>
    private async Task<(HealthProbe Probe, bool Abandoned)> RunCheckCoreAsync(string pluginId,
        FurionPluginHealthCheckRegistry.Entry entry, Action onAbandonedSettled, CancellationToken cancellationToken)
    {
        var started = _timeProvider.GetTimestamp();
        var registration = new HealthCheckRegistration(entry.Name, _ => entry.Check, failureStatus: null,
            [FurionPluginsHealthCheck.Tag, PluginTagPrefix + pluginId]);
        var context = new HealthCheckContext { Registration = registration };
        HealthCheckResult health = default;
        IReadOnlyDictionary<string, object>? data = null;
        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogHealthPhase,
            _options.PluginHost.HealthCheckTimeout, _logger, _timeProvider, CancellationToken: cancellationToken);
        var outcome = await FurionPluginWatchdog.GuardAsync(
            async cancel =>
            {
                health = await entry.Check.CheckHealthAsync(context, cancel).ConfigureAwait(false);
                data = ProjectData(health.Data);
            },
            call,
            trackAbandonedInvocations: true,
            abandonedSettled: onAbandonedSettled).ConfigureAwait(false);

        switch (outcome.Status)
        {
            case FurionPluginGuardStatus.Completed:
                return (new HealthProbe(entry.Name, health.Status, health.Description,
                    _timeProvider.GetElapsedTime(started), IsKernel: false, data), false);
            case FurionPluginGuardStatus.Canceled:
                cancellationToken.ThrowIfCancellationRequested();
                break;
            case FurionPluginGuardStatus.TimedOut:
                FurionMetrics.PluginHealthCheckTimeouts.Add(1);
                return (new HealthProbe(entry.Name, HealthStatus.Unhealthy,
                    $"Health check timed out after {_options.PluginHost.HealthCheckTimeout.TotalSeconds:0.##}s.",
                    _timeProvider.GetElapsedTime(started), IsKernel: false), true);
        }

        return (new HealthProbe(entry.Name, HealthStatus.Unhealthy, outcome.Exception?.GetBaseException().Message,
            _timeProvider.GetElapsedTime(started), IsKernel: false), false);
    }

    /// <summary>
    /// 一次检查的原始结果
    /// </summary>
    /// <param name="Name">检查项名称</param>
    /// <param name="Status">检查状态</param>
    /// <param name="Description">状态描述，为空表示不提供</param>
    /// <param name="Duration">检查耗时</param>
    /// <param name="IsKernel">是否为大脑内置检查</param>
    /// <param name="Data">附加数据，空表示不提供，默认空</param>
    /// <param name="Skipped">本轮是否跳过求值，默认假</param>
    private sealed record HealthProbe(
        string Name,
        HealthStatus Status,
        string? Description,
        TimeSpan Duration,
        bool IsKernel,
        IReadOnlyDictionary<string, object>? Data = null,
        bool Skipped = false);
}
