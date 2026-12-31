// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Residue;

/// <summary>
/// 插件卸载残留诊断器
/// </summary>
/// <remarks>
/// 报告只保存字符串结论，不引用插件程序集或类型。
/// 探针挂死或抛错时跳过，报告里写明结论未知。
/// 报告只在内存保留，宿主重启后清空。
/// </remarks>
internal sealed class FurionPluginResidueDiagnoser
{
    /// <summary>
    /// 内存中保留的报告上限，500
    /// </summary>
    internal const int MaxReports = 500;

    /// <summary>
    /// 深度取证脚本文件名
    /// </summary>
    private const string DeepDiagnosisScript = "diagnose-unload-residue.ps1";

    /// <summary>
    /// 单个探针的默认限时，2 秒
    /// </summary>
    private static readonly TimeSpan s_defaultProbeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 热卸载诊断附带的常见根因清单
    /// </summary>
    private static readonly string[] s_unknownRootCauses =
    [
        "A static event or static field may still hold a plugin object.",
        "A Timer, Thread, Task or long-running background work may still be running.",
        "An event handler or delegate subscribed to a host or third-party event may not have been unsubscribed.",
        "A closure captured by a host or third-party cache may still reference a plugin type."
    ];

    /// <summary>
    /// 宿主根服务，解析全部残留探针
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>
    /// 事件总线，发布诊断结果事件
    /// </summary>
    private readonly FurionEventBus _eventBus;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginResidueDiagnoser> _logger;

    /// <summary>
    /// 时钟，控制探针限时与报告时间戳
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 单个探针的限时
    /// </summary>
    private readonly TimeSpan _probeTimeout;

    /// <summary>
    /// 按插件标识保存的残留报告，数量有上限
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionPluginResidueReport> _reports = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化残留诊断器
    /// </summary>
    /// <param name="services">宿主根服务，解析全部残留探针</param>
    /// <param name="eventBus">事件总线，发布诊断结果事件</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
    /// <param name="probeTimeout">单个探针限时，默认 2 秒</param>
    /// <exception cref="ArgumentNullException">服务、事件总线或日志记录器为空时抛出</exception>
    public FurionPluginResidueDiagnoser(IServiceProvider services, FurionEventBus eventBus, ILogger<FurionPluginResidueDiagnoser> logger, TimeProvider? timeProvider = null, TimeSpan? probeTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(logger);
        _services = services;
        _eventBus = eventBus;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _probeTimeout = probeTimeout ?? s_defaultProbeTimeout;
    }

    /// <summary>
    /// 全部残留诊断报告，按生成时间从旧到新排列
    /// </summary>
    public IReadOnlyList<FurionPluginResidueReport> Reports =>
        [.. _reports.Values.OrderBy(static report => report.CheckedAtUtc)];

    /// <summary>
    /// 记录热卸载未当场回收的待重启报告
    /// </summary>
    /// <remarks>
    /// 归类为待重启收尾，重启后即干净，不计为需插件作者修复的泄漏。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contextReference">装载上下文弱引用，非运行时插件为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>残留报告，无装载上下文时返回已有报告</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<FurionPluginResidueReport> RecordUnloadRestartPendingAsync(string pluginId, WeakReference<AssemblyLoadContext>? contextReference, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (contextReference is null)
        {
            return await RecordNoLoadContextAsync(pluginId, cancellationToken).ConfigureAwait(false);
        }

        var started = _timeProvider.GetTimestamp();

        await FurionPluginUnloadCollection.CollectWithCompactionAsync(cancellationToken).ConfigureAwait(false);
        var alive = FurionPluginLoadContextProbe.IsAlive(contextReference);

        var checkedAtUtc = _timeProvider.GetUtcNow();
        if (!alive)
        {
            var cleanElapsed = _timeProvider.GetElapsedTime(started);
            var clean = new FurionPluginResidueReport(pluginId, FurionPluginResidueStatus.Clean, checkedAtUtc, loadContextReclaimed: true, elapsed: cleanElapsed);
            Store(clean);
            await PublishAsync(clean, cancellationToken).ConfigureAwait(false);
            return clean;
        }
        var probeResult = await RunProbesAsync(pluginId, contextReference, cancellationToken).ConfigureAwait(false);
        var leaks = probeResult.Leaks;
        var probes = probeResult.Probes;
        var elapsed = _timeProvider.GetElapsedTime(started);
        var causes = new List<string>
        {
            "The plugin was deactivated and removed, but its load context stayed alive past the bounded reclamation window; a host restart finishes the cleanup."
        };
        if (probes.Count > 0)
        {
            causes.Add("Probed source results: " + DescribeProbes(probes) + ".");
        }
        foreach (var failure in probeResult.Failures)
        {
            causes.Add($"{failure} did not complete; whether it still holds references is unknown, not clean.");
        }

        foreach (var leak in leaks)
        {
            causes.Add(leak.RetainedCount is { } count
                ? $"{leak.Source} retains {count} reference(s): {leak.Recommendation}"
                : $"{leak.Source}: {leak.Recommendation}");
            _logger.LogWarning("Plugin {PluginId} load context is still alive; {Source} retains {RetainedCount} reference(s). {Recommendation}", pluginId, leak.Source, leak.RetainedCount, leak.Recommendation);
        }

        var report = new FurionPluginResidueReport(
            pluginId,
            FurionPluginResidueStatus.RestartPending,
            checkedAtUtc,
            loadContextReclaimed: false,
            leaks: leaks,
            suspectedCauses: causes,
            elapsed: elapsed,
            deepDiagnosisHint: "Restart the host to finish removal.")
        { Probes = probes };
        Store(report);
        if (leaks.Count == 0)
        {
            _logger.LogWarning(
                "Plugin {PluginId} was deactivated and removed, but its load context is still alive; no application-side holder was found among {ProbeCount} probed source(s) ({ProbeSummary}); its load context is still in the runtime unload finalization, so a host restart finishes cleanup.",
                pluginId,
                probes.Count,
                DescribeProbes(probes));
        }
        else
        {
            _logger.LogWarning(
                "Plugin {PluginId} was deactivated and removed, but its load context is still alive; {HolderCount} holder probe(s) reported, and a host restart finishes cleanup.",
                pluginId,
                leaks.Count);
        }
        await PublishAsync(report, cancellationToken).ConfigureAwait(false);
        return report;
    }

    /// <summary>
    /// 记录一份无进程内装载上下文的报告
    /// </summary>
    /// <remarks>
    /// 这份报告只说明回收判定不适用，不表示已经零残留。
    /// 已有报告时保留原报告，不再写入无装载上下文状态。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>无装载上下文报告，已有报告返回原报告</returns>
    private async Task<FurionPluginResidueReport> RecordNoLoadContextAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (_reports.TryGetValue(pluginId, out var existing))
        {
            _logger.LogDebug("Plugin {PluginId} has no in-process load context now; the earlier residue report is kept.", pluginId);
            return existing;
        }

        var report = new FurionPluginResidueReport(
            pluginId,
            FurionPluginResidueStatus.NoLoadContext,
            _timeProvider.GetUtcNow(),
            loadContextReclaimed: false,
            suspectedCauses: ["The plugin has no in-process load context; assembly reclamation does not apply to it."]);
        Store(report);
        _logger.LogInformation("Plugin {PluginId} has no in-process load context; assembly reclamation does not apply.", pluginId);
        await PublishAsync(report, cancellationToken).ConfigureAwait(false);
        return report;
    }

    /// <summary>
    /// 诊断热插件卸载后的装载上下文残留
    /// </summary>
    /// <remarks>
    /// 需在脱离卸载调用栈的后台线程调用。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contextReference">装载上下文弱引用，非运行时插件为空</param>
    /// <param name="collectGarbage">是否先触发一次完整回收，默认真</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>残留报告，无装载上下文时返回已有报告</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<FurionPluginResidueReport> DiagnoseHotUnloadAsync(string pluginId, WeakReference<AssemblyLoadContext>? contextReference, bool collectGarbage = true, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (contextReference is null)
        {
            return await RecordNoLoadContextAsync(pluginId, cancellationToken).ConfigureAwait(false);
        }

        var started = _timeProvider.GetTimestamp();
        if (collectGarbage)
        {
            await FurionPluginUnloadCollection.CollectWithCompactionAsync(cancellationToken).ConfigureAwait(false);
        }
        var alive = FurionPluginLoadContextProbe.IsAlive(contextReference);
        var checkedAtUtc = _timeProvider.GetUtcNow();

        FurionPluginResidueReport report;
        if (!alive)
        {
            var elapsed = _timeProvider.GetElapsedTime(started);
            report = new FurionPluginResidueReport(pluginId, FurionPluginResidueStatus.Clean, checkedAtUtc, loadContextReclaimed: true, elapsed: elapsed);
            _logger.LogInformation("Plugin {PluginId} unloaded with no residue: its load context was reclaimed in {ElapsedMilliseconds} ms.", pluginId, elapsed.TotalMilliseconds);
        }
        else
        {
            var probeResult = await RunProbesAsync(pluginId, contextReference, cancellationToken).ConfigureAwait(false);
            var leaks = probeResult.Leaks;
            var probes = probeResult.Probes;
            var elapsed = _timeProvider.GetElapsedTime(started);
            var causes = new List<string>(s_unknownRootCauses);
            foreach (var failure in probeResult.Failures)
            {
                causes.Add($"{failure} did not complete; whether it still holds references is unknown, not clean.");
            }

            if (probes.Count > 0)
            {
                causes.Add("Probed source results: " + DescribeProbes(probes) + ".");
            }

            if (FurionPluginUnloadCollection.LastThrottleWindowFolded > 0)
            {
                causes.Add($"The previous {FurionPluginUnloadCollection.LastThrottleWindowFolded} probe attempt(s) were folded by the throttle window and ran no GC.");
            }

            report = leaks.Count > 0
                ? new FurionPluginResidueReport(pluginId, FurionPluginResidueStatus.LeakSuspected, checkedAtUtc, loadContextReclaimed: false, leaks: leaks, suspectedCauses: causes, elapsed: elapsed, deepDiagnosisHint: BuildDeepHint()) { Probes = probes }
                : new FurionPluginResidueReport(pluginId, FurionPluginResidueStatus.LeakSuspected, checkedAtUtc, loadContextReclaimed: false, suspectedCauses: causes, elapsed: elapsed, deepDiagnosisHint: BuildDeepHint()) { Probes = probes };

            foreach (var leak in leaks)
            {
                _logger.LogWarning("Plugin {PluginId} load context is still alive after unload; {Source} retains {RetainedCount} reference(s). {Recommendation}", pluginId, leak.Source, leak.RetainedCount, leak.Recommendation);
            }

            if (leaks.Count == 0)
            {
                _logger.LogWarning("Plugin {PluginId} load context is still alive after unload, but no built-in holder reports a residue among {ProbeCount} probed source(s) ({ProbeSummary}). A static event or field, timer, thread, uncancelled delegate or closure may hold it; run {Script} for the exact GC root chain.", pluginId, probes.Count, DescribeProbes(probes), DeepDiagnosisScript);
            }

            FurionMetrics.PluginUnloadContextLeaked.Add(1);
        }

        Store(report);
        await PublishAsync(report, cancellationToken).ConfigureAwait(false);
        return report;
    }

    /// <summary>
    /// 读取指定插件最近一份残留报告
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>报告，本进程未卸载过这个插件时为空</returns>
    public FurionPluginResidueReport? Find(string pluginId) => _reports.GetValueOrDefault(pluginId);

    /// <summary>
    /// 清除指定插件的残留报告
    /// </summary>
    /// <remarks>
    /// 插件重新安装或升级后应调用本方法清除旧报告。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    public void Clear(string pluginId) => _reports.TryRemove(pluginId, out _);

    /// <summary>
    /// 刷新旧版本副本残留标记
    /// </summary>
    /// <remarks>
    /// 备份已不存在时清掉标记，干净的残留报告一并移除。
    /// </remarks>
    internal void RefreshStaleBackupReports()
    {
        foreach (var pair in _reports)
        {
            if (!pair.Value.StaleBackup || HasStaleBackup(pair.Key))
            {
                continue;
            }

            pair.Value.StaleBackup = false;
            if (pair.Value is { Status: FurionPluginResidueStatus.Clean, Leaks.Count: 0 })
            {
                _reports.TryRemove(pair.Key, out _);
            }
        }
    }

    /// <summary>
    /// 限时并发枚举全部探针并收集残留
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="unloadedContext">已卸载装载上下文弱引用，探针按这个引用过滤新旧副本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>残留列表、失败或未完成探针来源与全部探针结果</returns>
    private async Task<(List<FurionPluginResidueLeak> Leaks, List<string> Failures, List<FurionPluginResidueProbeResult> Probes)> RunProbesAsync(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext, CancellationToken cancellationToken)
    {
        var probeSources = _services.GetServices<IFurionPluginResidueProbe>().ToArray();
        if (probeSources.Length == 0)
        {
            return ([], [], []);
        }

        var outcomes = await Task.WhenAll(probeSources
            .Select(probe => RunProbeAsync(probe, pluginId, unloadedContext, cancellationToken)))
            .ConfigureAwait(false);

        var leaks = new List<FurionPluginResidueLeak>();
        var failures = new List<string>();
        var probes = new List<FurionPluginResidueProbeResult>();
        foreach (var outcome in outcomes)
        {
            if (!outcome.Succeeded)
            {
                failures.Add(outcome.Source);
                probes.Add(new FurionPluginResidueProbeResult(outcome.Source, FurionPluginResidueProbeStatus.Failed));
                _logger.LogWarning("Residue probe {Source} for plugin {PluginId} timed out or failed and was skipped; the probe result is unknown, not clean.", outcome.Source, pluginId);
                continue;
            }

            if (outcome.Outcome.Status == FurionPluginResidueProbeStatus.Clean)
            {
                probes.Add(new FurionPluginResidueProbeResult(outcome.Source, FurionPluginResidueProbeStatus.Clean));
                continue;
            }

            if (outcome.Outcome.Status == FurionPluginResidueProbeStatus.Leak && outcome.Outcome.Leak is not null)
            {
                leaks.Add(outcome.Outcome.Leak);
                probes.Add(new FurionPluginResidueProbeResult(outcome.Source, FurionPluginResidueProbeStatus.Leak));
                continue;
            }

            failures.Add(outcome.Source);
            probes.Add(new FurionPluginResidueProbeResult(outcome.Source, FurionPluginResidueProbeStatus.Unknown));
            _logger.LogWarning("Residue probe {Source} for plugin {PluginId} did not complete ({Detail}); the probe result is unknown, not clean.", outcome.Source, pluginId, outcome.Outcome.Detail ?? "no detail was reported");
        }

        return (leaks, failures, probes);
    }

    /// <summary>
    /// 限时执行单个探针
    /// </summary>
    /// <remarks>
    /// 超时后不等待探针结束，结局按未运行返回。
    /// </remarks>
    /// <param name="probe">残留探针</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="unloadedContext">已卸载装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>探针来源、结构化结局与是否成功</returns>
    private async Task<(string Source, FurionPluginResidueProbeOutcome Outcome, bool Succeeded)> RunProbeAsync(
        IFurionPluginResidueProbe probe, string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext,
        CancellationToken cancellationToken)
    {
        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, _probeTimeout, _logger, _timeProvider, CancellationToken: cancellationToken);
        if (probe is IFurionPluginResidueProbeWithOutcome detailed)
        {
            var structured = FurionPluginResidueProbeOutcome.Incomplete("probe did not run");
            var guarded = await FurionPluginWatchdog.GuardBlockingAsync(
                () => structured = detailed.InspectOutcome(pluginId, unloadedContext), call).ConfigureAwait(false);
            return (probe.Source, guarded.Succeeded ? structured : FurionPluginResidueProbeOutcome.Incomplete("probe did not run"), guarded.Succeeded);
        }

        FurionPluginResidueLeak? found = null;
        var outcome = await FurionPluginWatchdog.GuardBlockingAsync(
            () => found = probe.Inspect(pluginId, unloadedContext), call).ConfigureAwait(false);
        if (!outcome.Succeeded)
        {
            return (probe.Source, FurionPluginResidueProbeOutcome.Incomplete("probe did not run"), false);
        }

        return (probe.Source, found is null ? FurionPluginResidueProbeOutcome.Clean : FurionPluginResidueProbeOutcome.FromLeak(found), true);
    }

    /// <summary>
    /// 把探针结果压成一行可读摘要
    /// </summary>
    /// <param name="probes">探针结果</param>
    /// <returns>探针结果摘要，没有探针时说明未注册</returns>
    private static string DescribeProbes(IReadOnlyList<FurionPluginResidueProbeResult> probes) =>
        probes.Count == 0
            ? "no residue probe is registered"
            : string.Join(", ", probes.Select(static probe => probe.Source + "=" + probe.Status.ToString().ToLowerInvariant()));

    /// <summary>
    /// 记录旧版本副本残留
    /// </summary>
    /// <remarks>
    /// 升级备份删不掉时调用，报告为已回收并带旧版本副本标记。
    /// 这类残留不需要重启宿主，启动清扫与周期清扫会重试删除。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>旧版本副本残留报告</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginResidueReport RecordStaleBackup(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var report = new FurionPluginResidueReport(pluginId, FurionPluginResidueStatus.Clean, _timeProvider.GetUtcNow(), loadContextReclaimed: true);
        Store(report);
        _logger.LogInformation("Plugin {PluginId} keeps its previous version backup; the directory is removed by the startup or periodic residue sweep.", pluginId);
        return report;
    }

    /// <summary>
    /// 保存报告
    /// </summary>
    /// <param name="report">残留报告</param>
    private void Store(FurionPluginResidueReport report)
    {
        report.StaleBackup = HasStaleBackup(report.PluginId);
        _reports[report.PluginId] = report;
        while (_reports.Count > MaxReports)
        {
            var oldest = _reports.Values.OrderBy(static item => item.CheckedAtUtc).First();
            _reports.TryRemove(oldest.PluginId, out _);
        }
    }

    /// <summary>
    /// 判断插件是否留有升级备份目录
    /// </summary>
    /// <remarks>
    /// 存储不支持探测时按没有备份处理。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>存在备份目录返回真</returns>
    private bool HasStaleBackup(string pluginId) =>
        _services.GetService<IFurionPluginStorage>() is IFurionPluginBackupProbe probe && probe.HasBackup(pluginId);

    /// <summary>
    /// 发布诊断结果事件
    /// </summary>
    /// <param name="report">残留报告</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task PublishAsync(FurionPluginResidueReport report, CancellationToken cancellationToken) =>
        _eventBus.PublishAsync(new FurionPluginUnloadResidueDiagnosedEvent(report.PluginId, report.Status, report.LoadContextReclaimed, report.Leaks.Count), cancellationToken);

    /// <summary>
    /// 生成深度取证指引
    /// </summary>
    /// <returns>英文取证指引</returns>
    private static string BuildDeepHint() =>
        $"Run {DeepDiagnosisScript} against the running host to capture a dump and print the GC roots that keep the load context alive.";
}
