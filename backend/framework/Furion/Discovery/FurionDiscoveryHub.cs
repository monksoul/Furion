// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Discovery;

/// <summary>
/// 自动发现中枢
/// </summary>
/// <remarks>
/// 来源登记可并发执行，声明登记与来源登记互斥。
/// 单个类型装载超时只跳过这个类型，其余声明继续。
/// 退役拿不到声明锁时转后台限期执行，超时未释放的句柄等到宿主重启。
/// </remarks>
/// <param name="eventBus">事件总线，默认空表示不广播发现事件</param>
/// <param name="store">观测存储，默认空表示观测面未启用</param>
/// <param name="logger">日志记录器，默认空表示不记录日志</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
/// <param name="options">大脑配置，默认空时用内置启动与停机限时</param>
internal sealed partial class FurionDiscoveryHub(
    IFurionEventBus? eventBus = null,
    IFurionDiscoveryStore? store = null,
    ILogger<FurionDiscoveryHub>? logger = null,
    TimeProvider? timeProvider = null,
    FurionOptions? options = null)
{
    /// <summary>
    /// 已登记来源
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionDiscoverySourceEntry> _sources = new(StringComparer.Ordinal);

    /// <summary>
    /// 已登记声明
    /// </summary>
    private readonly List<FurionDiscoveryDeclaration> _declarations = [];

    /// <summary>
    /// 登记与退役同步锁，只保护来源表与声明表
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 装载读写闸，来源装载共享，声明登记独占
    /// </summary>
    private readonly FurionDiscoveryGate _gate = new();

    /// <summary>
    /// 后台等待声明锁的退役任务
    /// </summary>
    private readonly ConcurrentDictionary<Task, byte> _deferredRetirements = new();

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionDiscoveryHub> _logger = logger ?? NullLogger<FurionDiscoveryHub>.Instance;

    /// <summary>
    /// 超时装载的句柄撤销失败次数
    /// </summary>
    private int _abandonedHandleReleaseFailures = 0;

    /// <summary>
    /// 超时装载的句柄撤销失败次数
    /// </summary>
    internal int AbandonedHandleReleaseFailureCount => Volatile.Read(ref _abandonedHandleReleaseFailures);

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 单个类型装载与声明锁等待的激活限时
    /// </summary>
    private readonly TimeSpan _activationTimeout = options?.PluginHost.StartupTimeout ?? FurionDefaults.PluginStartupTimeout;

    /// <summary>
    /// 退役步骤限时
    /// </summary>
    private readonly TimeSpan _shutdownTimeout = options?.PluginHost.ShutdownTimeout ?? FurionDefaults.PluginShutdownTimeout;

    /// <summary>
    /// 登记能力发现声明
    /// </summary>
    /// <param name="declaration">能力发现声明</param>
    /// <exception cref="ArgumentNullException">声明为空时抛出</exception>
    /// <exception cref="TimeoutException">登记锁在限时内没有释放时抛出</exception>
    public async Task DeclareAsync(FurionDiscoveryDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);

        List<(string PluginId, List<FurionDiscoveryMatch> Matches)>? pending = null;
        var lease = await _gate.AcquireExclusiveAsync(_activationTimeout).ConfigureAwait(false)
            ?? throw new TimeoutException($"The discovery declaration gate stayed busy for {_activationTimeout}; the declaration was rejected.");

        try
        {
            FurionDiscoverySourceEntry[] sources;
            lock (_sync)
            {
                _declarations.Add(declaration);
                _declarations.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
                sources = [.. _sources.Values];
            }

            foreach (var entry in sources)
            {
                await LoadDeclarationAsync(entry, declaration).ConfigureAwait(false);
                var failures = DrainFailures(entry);
                if (failures.Count > 0)
                {
                    pending ??= [];
                    pending.Add((entry.Source.PluginId, failures));
                }
            }
        }
        finally
        {
            lease.Dispose();
        }

        await PublishPendingAsync(pending).ConfigureAwait(false);
    }

    /// <summary>
    /// 登记发现来源
    /// </summary>
    /// <remarks>
    /// 来源内容未变化时复用已有装载。
    /// 内容变化时装载新内容，新内容全部装载失败时保留原内容。
    /// 新来源首次装载全部失败时返回未登记的句柄。
    /// </remarks>
    /// <param name="source">发现来源</param>
    /// <returns>来源登记句柄</returns>
    /// <exception cref="ArgumentNullException">来源或来源标识为空时抛出</exception>
    /// <exception cref="ArgumentException">来源标识为空或只含空白时抛出</exception>
    /// <exception cref="TimeoutException">登记锁在限时内没有释放时抛出</exception>
    public async Task<FurionDiscoverySourceRegistration> RegisterSourceAsync(FurionDiscoverySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceId);

        FurionDiscoverySourceRegistration registration;
        var supersededEvents = new List<FurionRegistrationSupersededEvent>();
        var failures = new List<(string PluginId, List<FurionDiscoveryMatch> Matches)>();
        var lease = await _gate.AcquireSharedAsync(_activationTimeout).ConfigureAwait(false)
            ?? throw new TimeoutException($"The discovery declaration gate stayed busy for {_activationTimeout}; the source registration was rejected.");

        try
        {
            FurionDiscoveryDeclaration[] declarations;
            FurionDiscoverySourceEntry? existing;
            FurionDiscoverySourceEntry? abandoned = null;
            FurionDiscoverySourceEntry? loaded = null;
            lock (_sync)
            {
                declarations = [.. _declarations];
                _sources.TryGetValue(source.SourceId, out existing);
            }

            if (existing is not null)
            {
                if (string.Equals(existing.Source.ContentFingerprint, source.ContentFingerprint, StringComparison.Ordinal))
                {
                    _logger.LogDebug("Discovery source '{SourceId}' of plugin '{PluginId}' is unchanged; the registration is reused.", source.SourceId, source.PluginId);
                    registration = new FurionDiscoverySourceRegistration(this, existing, true, existing.Scanned, existing.Loaded, existing.Failed, existing.Elapsed);
                }
                else
                {
                    var candidate = await LoadAsync(source, declarations).ConfigureAwait(false);
                    loaded = candidate;
                    if (candidate.Rejected)
                    {
                        _logger.LogError("Discovery source '{SourceId}' of plugin '{PluginId}' failed to load; the previous content is retained.", source.SourceId, source.PluginId);
                        registration = new FurionDiscoverySourceRegistration(this, existing, true, candidate.Scanned, candidate.Loaded, candidate.Failed, candidate.Elapsed);
                        abandoned = candidate;
                    }
                    else
                    {
                        List<FurionDiscoverySourceEntry> displaced;
                        lock (_sync)
                        {
                            displaced = SupersedeSharedAssemblyOwners(source, candidate);
                            _sources[source.SourceId] = candidate;
                        }

                        displaced.Insert(0, existing);
                        await RetireAllAsync(displaced, source.PluginId, supersededEvents).ConfigureAwait(false);
                        registration = new FurionDiscoverySourceRegistration(this, candidate, true, candidate.Scanned, candidate.Loaded, candidate.Failed, candidate.Elapsed);
                    }
                }
            }
            else
            {
                var entry = await LoadAsync(source, declarations).ConfigureAwait(false);
                loaded = entry;
                if (entry.Rejected)
                {
                    _logger.LogError("Discovery source '{SourceId}' of plugin '{PluginId}' failed to load; it stays unregistered.", source.SourceId, source.PluginId);
                    registration = new FurionDiscoverySourceRegistration(this, entry, false, entry.Scanned, entry.Loaded, entry.Failed, entry.Elapsed);
                    abandoned = entry;
                }
                else
                {
                    List<FurionDiscoverySourceEntry> displaced;
                    lock (_sync)
                    {
                        displaced = SupersedeSharedAssemblyOwners(source, entry);
                        _sources[source.SourceId] = entry;
                    }

                    await RetireAllAsync(displaced, source.PluginId, supersededEvents).ConfigureAwait(false);
                    _logger.LogDebug("Discovery source '{SourceId}' of plugin '{PluginId}' registered with {Scanned} type(s) and {Loaded} registration(s).", source.SourceId, source.PluginId, entry.Scanned, entry.Loaded);
                    registration = new FurionDiscoverySourceRegistration(this, entry, true, entry.Scanned, entry.Loaded, entry.Failed, entry.Elapsed);
                }
            }

            if (loaded is not null)
            {
                var drained = DrainFailures(loaded);
                if (drained.Count > 0)
                {
                    failures.Add((loaded.Source.PluginId, drained));
                }
            }

            if (abandoned is not null)
            {
                await RetireAsync(abandoned, FurionDiscoveryRetireReason.Retired, supersede: false).ConfigureAwait(false);
            }
        }
        finally
        {
            lease.Dispose();
        }

        await PublishPendingAsync(failures).ConfigureAwait(false);
        foreach (var item in supersededEvents)
        {
            await PublishSupersededAsync(item).ConfigureAwait(false);
        }

        return registration;
    }

    /// <summary>
    /// 退役一批被覆盖的来源条目
    /// </summary>
    /// <param name="entries">被覆盖来源条目</param>
    /// <param name="currentProvider">现提供者插件标识</param>
    /// <param name="events">待广播覆盖事件清单</param>
    private async Task RetireAllAsync(IReadOnlyList<FurionDiscoverySourceEntry> entries, string currentProvider, List<FurionRegistrationSupersededEvent> events)
    {
        foreach (var entry in entries)
        {
            var superseded = await RetireAsync(entry, FurionDiscoveryRetireReason.Retired, supersede: true).ConfigureAwait(false);
            AddSuperseded(superseded, entry.Source.PluginId, currentProvider, events);
        }
    }

    /// <summary>
    /// 取走并清空来源待广播的装载失败
    /// </summary>
    /// <param name="entry">来源条目</param>
    /// <returns>待广播命中清单</returns>
    private static List<FurionDiscoveryMatch> DrainFailures(FurionDiscoverySourceEntry entry)
    {
        if (entry.FailedMatches.Count == 0)
        {
            return [];
        }

        var failures = new List<FurionDiscoveryMatch>(entry.FailedMatches);
        entry.FailedMatches.Clear();
        return failures;
    }

    /// <summary>
    /// 广播装载失败
    /// </summary>
    /// <param name="pending">待广播清单，空表示无失败</param>
    private async Task PublishPendingAsync(List<(string PluginId, List<FurionDiscoveryMatch> Matches)>? pending)
    {
        if (pending is null)
        {
            return;
        }

        foreach (var (pluginId, matches) in pending)
        {
            foreach (var match in matches)
            {
                await PublishFailureAsync(pluginId, match).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 注销一个来源登记句柄
    /// </summary>
    /// <remarks>
    /// 同一来源的最后一个登记句柄注销时立即摘除来源，句柄释放转到后台。
    /// 插件无剩余来源时清空这个插件的观测记录。
    /// 后台释放等锁有期限，超时只留下未释放的句柄。
    /// </remarks>
    /// <param name="entry">来源条目</param>
    /// <param name="reason">退役缘由</param>
    /// <exception cref="ArgumentNullException">来源条目为空时抛出</exception>
    public void Unregister(FurionDiscoverySourceEntry entry, FurionDiscoveryRetireReason reason)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.TryReleaseRegistration())
        {
            return;
        }

        if (!TryDetach(entry))
        {
            return;
        }

        var deferred = Task.Run(async () =>
        {
            IDisposable? lease = null;
            try
            {
                lease = await _gate.AcquireSharedAsync(_activationTimeout).ConfigureAwait(false);
                if (lease is null)
                {
                    _logger.LogWarning("The deferred retirement of discovery source '{SourceId}' could not acquire the declaration gate within {TimeoutMilliseconds} ms; its load handles stay unreleased until the host restarts.", entry.Source.SourceId, _activationTimeout.TotalMilliseconds);
                    return;
                }

                await ReleaseDetachedAsync(entry, reason).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "The deferred retirement of discovery source '{SourceId}' failed; its load handles stay unregistered until the host restarts.", entry.Source.SourceId);
            }
            finally
            {
                lease?.Dispose();
            }
        });
        _deferredRetirements.TryAdd(deferred, 0);
        _ = deferred.ContinueWith(
            static (task, state) => ((ConcurrentDictionary<Task, byte>)state!).TryRemove(task, out _),
            _deferredRetirements,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>
    /// 等待后台退役任务结束
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    internal async Task DrainDeferredRetirementsAsync(CancellationToken cancellationToken)
    {
        var pending = _deferredRetirements.Keys.ToArray();
        if (pending.Length > 0)
        {
            await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 摘除来源登记
    /// </summary>
    /// <remarks>
    /// 只摘除仍是当前登记的那一条，已被新内容替换的旧登记不重复摘下。
    /// </remarks>
    /// <param name="entry">来源条目</param>
    /// <returns>本次调用摘除成功返回真</returns>
    private bool TryDetach(FurionDiscoverySourceEntry entry)
    {
        lock (_sync)
        {
            return _sources.TryGetValue(entry.Source.SourceId, out var current)
                && ReferenceEquals(current, entry)
                && _sources.TryRemove(entry.Source.SourceId, out _);
        }
    }

    /// <summary>
    /// 释放已摘除来源的句柄与观测记录
    /// </summary>
    /// <remarks>
    /// 只有第一次调用真正执行释放，重复调用直接返回。
    /// </remarks>
    /// <param name="entry">来源条目</param>
    /// <param name="reason">退役缘由</param>
    private async Task ReleaseDetachedAsync(FurionDiscoverySourceEntry entry, FurionDiscoveryRetireReason reason)
    {
        if (!entry.TryBeginRetirement())
        {
            return;
        }

        await RetireAsync(entry, reason, supersede: false).ConfigureAwait(false);
        if (store is not null && !HasSources(entry.Source.PluginId))
        {
            await store.RemoveAsync(entry.Source.PluginId).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 判断插件是否还有已登记来源
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>仍有来源返回真</returns>
    private bool HasSources(string pluginId)
    {
        lock (_sync)
        {
            return _sources.Values.Any(source => string.Equals(source.Source.PluginId, pluginId, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// 装载单个来源
    /// </summary>
    /// <param name="source">发现来源</param>
    /// <param name="declarations">声明快照</param>
    /// <returns>来源条目</returns>
    private async Task<FurionDiscoverySourceEntry> LoadAsync(FurionDiscoverySource source, IReadOnlyList<FurionDiscoveryDeclaration> declarations)
    {
        var entry = new FurionDiscoverySourceEntry(source);
        var started = _timeProvider.GetTimestamp();
        IReadOnlyList<Type> types;
        try
        {
            types = GetLoadableTypes(source.Assembly);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            entry.Failed = 1;
            entry.Rejected = true;
            entry.Elapsed = _timeProvider.GetElapsedTime(started);
            _logger.LogError(exception, "Discovery source '{SourceId}' of plugin '{PluginId}' failed to enumerate types.", source.SourceId, source.PluginId);
            await WriteRecordAsync(source, FurionDiscoveryFamilyNames.Source, null, source.Assembly.GetName().Name, source.Assembly.GetName().Name, FurionDiscoveryDeclarationKind.Native, FurionDiscoveryStatus.Failed, FurionDefaults.DiscoveryDeclarationFailedCode, null, entry);
            return entry;
        }

        entry.Types = [.. types.OrderBy(static type => type.FullName, StringComparer.Ordinal)];
        entry.Scanned = types.Count;
        foreach (var declaration in declarations)
        {
            await LoadDeclarationAsync(entry, declaration).ConfigureAwait(false);
        }

        entry.Elapsed = _timeProvider.GetElapsedTime(started);
        entry.Rejected = entry is { Failed: > 0, Loaded: 0 };
        return entry;
    }

    /// <summary>
    /// 按声明的命中面装载单个来源
    /// </summary>
    /// <param name="entry">来源条目</param>
    /// <param name="declaration">能力发现声明</param>
    private async Task LoadDeclarationAsync(FurionDiscoverySourceEntry entry, FurionDiscoveryDeclaration declaration)
    {
        foreach (var type in entry.Types)
        {
            if (type.IsAbstract)
            {
                continue;
            }

            foreach (var match in declaration.Match(entry.Source, type))
            {
                var namings = ResolveNamings(declaration, match);
                IFurionDiscoveryLoadHandle? handle = null;
                Exception? loadFault = null;
                var loadTimedOut = false;
                if (declaration.ActivatesPluginAtLoad)
                {
                    var call = new FurionPluginGuardCall(entry.Source.PluginId, FurionDefaults.WatchdogActivationPhase, _activationTimeout, _logger, _timeProvider);
                    var outcome = await FurionPluginWatchdog.GuardAsync(
                        _ =>
                        {
                            handle = declaration.Load(match);
                            return Task.CompletedTask;
                        },
                        call,
                        abandonedSettled: () => ReleaseAbandonedHandle(handle, entry)).ConfigureAwait(false);
                    if (outcome.Status != FurionPluginGuardStatus.Completed)
                    {
                        loadFault = outcome.Exception ?? new OperationCanceledException("The discovery load did not complete within its activation window.");
                        loadTimedOut = outcome.Status == FurionPluginGuardStatus.TimedOut;
                    }
                }
                else
                {
                    try
                    {
                        handle = declaration.Load(match);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        loadFault = exception;
                    }
                }

                if (loadFault is not null)
                {
                    entry.Failed++;
                    if (loadTimedOut)
                    {
                        _logger.LogError("Discovery declaration '{Declaration}' of plugin '{PluginId}' timed out activating type '{Type}' after {TimeoutSeconds:0.##}s and skipped it; the remaining declarations continue.", declaration.Name, entry.Source.PluginId, match.Type.FullName, _activationTimeout.TotalSeconds);
                    }
                    else
                    {
                        _logger.LogError(loadFault, "Discovery declaration '{Declaration}' of plugin '{PluginId}' failed to load type '{Type}'; the remaining declarations continue.", declaration.Name, entry.Source.PluginId, match.Type.FullName);
                    }

                    var fallback = namings[0];
                    await WriteRecordAsync(entry.Source, fallback.Family, fallback.ContractTypeName, match.Type.FullName, match.Type.Assembly.GetName().Name, match.Signal, FurionDiscoveryStatus.Failed, FurionDefaults.DiscoveryDeclarationFailedCode, match.Evidence, entry);
                    entry.FailedMatches.Add(match);
                    continue;
                }

                if (handle is not null)
                {
                    entry.Handles.Add(handle);
                }

                entry.Loaded++;
                foreach (var naming in namings)
                {
                    await WriteRecordAsync(entry.Source, naming.Family, naming.ContractTypeName, match.Type.FullName, match.Type.Assembly.GetName().Name, match.Signal, FurionDiscoveryStatus.Active, null, match.Evidence, entry);
                }

                _logger.LogDebug("Discovery declaration '{Declaration}' of plugin '{PluginId}' loaded type '{Type}' by {Signal} signal.", declaration.Name, entry.Source.PluginId, match.Type.FullName, match.Signal);
            }
        }
    }

    /// <summary>
    /// 撤销超时装载返回的句柄
    /// </summary>
    /// <remarks>
    /// 装载超时后装载任务仍会继续，句柄在任务结束后撤销。
    /// 撤销失败时记警告并计入残留诊断。
    /// </remarks>
    /// <param name="handle">超时装载返回的句柄，装载未返回句柄时为空</param>
    /// <param name="entry">来源条目</param>
    private void ReleaseAbandonedHandle(IFurionDiscoveryLoadHandle? handle, FurionDiscoverySourceEntry entry)
    {
        if (handle is null)
        {
            return;
        }

        try
        {
            handle.Release(FurionDiscoveryRetireReason.Retired);
        }
        catch (Exception exception)
        {
            Interlocked.Increment(ref _abandonedHandleReleaseFailures);
            _logger.LogWarning(exception,
                "Releasing the handle of a discovery load that timed out for plugin '{PluginId}' failed; the handle is left to the reclaimer and counted in the residual diagnostics.",
                entry.Source.PluginId);
        }
    }

    /// <summary>
    /// 退役来源条目
    /// </summary>
    /// <param name="entry">来源条目</param>
    /// <param name="reason">退役缘由</param>
    /// <param name="supersede">是否把对应来源的生效记录转为被覆盖</param>
    /// <returns>被覆盖记录的目标契约类型全名清单</returns>
    private async Task<List<string>> RetireAsync(FurionDiscoverySourceEntry entry, FurionDiscoveryRetireReason reason, bool supersede)
    {
        var supersededContracts = new List<string>();
        var deadline = _timeProvider.GetUtcNow() + _shutdownTimeout;
        for (var index = entry.Handles.Count - 1; index >= 0; index--)
        {
            var handle = entry.Handles[index];
            await RunRetirementStepAsync(() => handle.Release(reason), "Releasing a discovery load handle of plugin '" + entry.Source.PluginId + "' failed;", entry, deadline).ConfigureAwait(false);
        }

        entry.Handles.Clear();
        for (var index = _declarations.Count - 1; index >= 0; index--)
        {
            var unload = _declarations[index].Unload;
            if (unload is null)
            {
                continue;
            }

            await RunRetirementStepAsync(() => unload(entry.Source, reason), "The discovery unload callback '" + _declarations[index].Name + "' of plugin '" + entry.Source.PluginId + "' failed;", entry, deadline).ConfigureAwait(false);
        }

        if (supersede && store is not null)
        {
            foreach (var record in entry.Records)
            {
                if (record.ContractTypeName is null)
                {
                    continue;
                }

                try
                {
                    if (store is FurionDiscoveryStore concreteStore)
                    {
                        concreteStore.Supersede(record.PluginId, record.ContractTypeName, record.TimestampUtc);
                    }
                    else
                    {
                        await store.SupersedeAsync(record.PluginId, record.ContractTypeName).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogWarning(exception, "Marking a discovery record of plugin '{PluginId}' as superseded failed; the retirement continues.", record.PluginId);
                }

                if (!supersededContracts.Contains(record.ContractTypeName))
                {
                    supersededContracts.Add(record.ContractTypeName);
                }
            }
        }

        entry.Types = [];
        entry.Records.Clear();
        entry.Scanned = 0;
        return supersededContracts;
    }

    /// <summary>
    /// 限时执行一个退役步骤，超时不阻断退役
    /// </summary>
    /// <param name="step">撤销步骤</param>
    /// <param name="warning">非正常结束时记录的告警前缀</param>
    /// <param name="entry">来源条目</param>
    /// <param name="deadline">整次退役的截止时刻</param>
    private async Task RunRetirementStepAsync(Action step, string warning, FurionDiscoverySourceEntry entry, DateTimeOffset deadline)
    {
        var remaining = deadline - _timeProvider.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            _logger.LogWarning("The retirement budget of plugin '{PluginId}' was exhausted; the remaining discovery handles are left to the reclaimer.", entry.Source.PluginId);
            return;
        }

        var call = new FurionPluginGuardCall(entry.Source.PluginId, FurionDefaults.WatchdogDisposePhase, remaining < _shutdownTimeout ? remaining : _shutdownTimeout, _logger, _timeProvider);
        var outcome = await FurionPluginWatchdog.GuardBlockingAsync(step, call).ConfigureAwait(false);
        if (outcome.Status != FurionPluginGuardStatus.Completed)
        {
            _logger.LogWarning(outcome.Exception, "{Warning} The retirement continues.", warning);
        }
    }

    /// <summary>
    /// 写一条发现记录
    /// </summary>
    /// <param name="source">发现来源</param>
    /// <param name="family">发现族名</param>
    /// <param name="contractTypeName">目标契约类型全名</param>
    /// <param name="implementationTypeName">实现类型全名</param>
    /// <param name="sourceAssembly">来源程序集简单名</param>
    /// <param name="kind">声明方式</param>
    /// <param name="status">登记状态</param>
    /// <param name="failureCode">失败冻结码</param>
    /// <param name="evidence">胜出证据</param>
    /// <param name="entry">来源条目，空表示不登记撤销清单</param>
    private async Task WriteRecordAsync(FurionDiscoverySource source, string family, string? contractTypeName, string? implementationTypeName, string? sourceAssembly, FurionDiscoveryDeclarationKind kind, FurionDiscoveryStatus status, string? failureCode, string? evidence, FurionDiscoverySourceEntry? entry)
    {
        if (store is null)
        {
            return;
        }

        var record = new FurionDiscoveryRecord(source.PluginId, family, contractTypeName, implementationTypeName ?? source.SourceId, sourceAssembly ?? source.Assembly.GetName().Name!, kind, status, failureCode, _timeProvider.GetUtcNow())
        {
            Evidence = evidence
        };
        try
        {
            await store.WriteAsync(record).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Writing a discovery record of plugin '{PluginId}' failed; discovery continues without this observation record.", source.PluginId);
            return;
        }

        entry?.Records.Add(record);
    }

    /// <summary>
    /// 广播发现失败
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="match">发现命中</param>
    private async Task PublishFailureAsync(string pluginId, FurionDiscoveryMatch match)
    {
        if (eventBus is null)
        {
            return;
        }

        try
        {
            await eventBus.PublishAsync(new FurionDiscoveryFailedEvent(pluginId, match.Signal, match.Type.FullName ?? match.Type.Name, FurionDefaults.DiscoveryDeclarationFailedCode)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Publishing a discovery failure of plugin '{PluginId}' failed.", pluginId);
        }
    }

    /// <summary>
    /// 广播覆盖事件
    /// </summary>
    /// <param name="item">覆盖事件</param>
    private async Task PublishSupersededAsync(FurionRegistrationSupersededEvent item)
    {
        if (eventBus is null)
        {
            return;
        }

        try
        {
            await eventBus.PublishAsync(item).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Publishing a registration superseded event of plugin '{PluginId}' failed.", item.PluginId);
        }
    }

    /// <summary>
    /// 把被覆盖契约名转成覆盖事件
    /// </summary>
    /// <param name="contracts">被覆盖契约类型全名清单</param>
    /// <param name="previousProvider">原提供者插件标识</param>
    /// <param name="currentProvider">现提供者插件标识</param>
    /// <param name="events">待广播事件清单</param>
    private static void AddSuperseded(IReadOnlyList<string> contracts, string previousProvider, string currentProvider, List<FurionRegistrationSupersededEvent> events)
    {
        foreach (var contract in contracts)
        {
            events.Add(new FurionRegistrationSupersededEvent(previousProvider, contract, previousProvider, currentProvider));
        }
    }

    /// <summary>
    /// 摘除与本来源共用同一内容指纹的其他来源
    /// </summary>
    /// <remarks>
    /// 只摘除来源表，句柄释放交给调用方。
    /// 只在同一插件内摘除，其他插件相同内容时互不影响。
    /// </remarks>
    /// <param name="source">新登记来源</param>
    /// <param name="current">新来源条目</param>
    /// <returns>被摘除的来源条目清单</returns>
    private List<FurionDiscoverySourceEntry> SupersedeSharedAssemblyOwners(FurionDiscoverySource source, FurionDiscoverySourceEntry current)
    {
        var displaced = new List<FurionDiscoverySourceEntry>();
        foreach (var other in _sources.Values
            .Where(item => !ReferenceEquals(item, current)
                && string.Equals(item.Source.PluginId, source.PluginId, StringComparison.Ordinal)
                && string.Equals(item.Source.ContentFingerprint, source.ContentFingerprint, StringComparison.Ordinal))
            .ToArray())
        {
            if (_sources.TryRemove(other.Source.SourceId, out var removed))
            {
                displaced.Add(removed);
            }
        }

        return displaced;
    }

    /// <summary>
    /// 读取归属插件的来源条目
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>按来源标识序数排序的来源条目</returns>
    private IReadOnlyList<FurionDiscoverySourceEntry> Ordered(string pluginId) => [.. _sources.Values.Where(entry => string.Equals(entry.Source.PluginId, pluginId, StringComparison.Ordinal)).OrderBy(static entry => entry.Source.SourceId, StringComparer.Ordinal)];

    /// <summary>
    /// 读取程序集全部可装载类型
    /// </summary>
    /// <param name="assembly">目标程序集</param>
    /// <returns>可装载类型清单</returns>
    private IReadOnlyList<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            _logger.LogWarning(exception, "Discovery source assembly {Assembly} failed to load some types; discovery continues with the loaded types.", assembly.FullName);
            return [.. exception.Types.Where(static type => type is not null).Select(static type => type!)];
        }
    }

    /// <summary>
    /// 判定类型是否实现契约
    /// </summary>
    /// <param name="type">候选类型</param>
    /// <param name="contractType">契约类型，可为开放泛型</param>
    /// <returns>是否实现</returns>
    private static bool Implements(Type type, Type contractType)
    {
        if (!contractType.IsGenericTypeDefinition)
        {
            return contractType.IsAssignableFrom(type);
        }

        foreach (var implemented in type.GetInterfaces())
        {
            if (implemented.IsGenericType && implemented.GetGenericTypeDefinition() == contractType)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 读取命中对应的目标契约类型全名
    /// </summary>
    /// <param name="match">发现命中</param>
    /// <returns>契约类型全名，清单声明时为空</returns>
    private static string? ContractTypeName(FurionDiscoveryMatch match) => match.Signal is FurionDiscoveryDeclarationKind.Manifest ? null : match.Evidence;

    /// <summary>
    /// 解析命中的全部观测命名
    /// </summary>
    /// <remarks>
    /// 多条投影失败或为空时回退到单条命名。
    /// </remarks>
    /// <param name="declaration">能力发现声明</param>
    /// <param name="match">发现命中</param>
    /// <returns>观测命名清单，至少一条</returns>
    private IReadOnlyList<(string Family, string? ContractTypeName)> ResolveNamings(FurionDiscoveryDeclaration declaration, FurionDiscoveryMatch match)
    {
        if (declaration.NamingMany is { } namingMany)
        {
            try
            {
                var projected = namingMany(match);
                if (projected.Count > 0)
                {
                    return projected;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "The discovery naming projection '{Declaration}' of plugin '{PluginId}' failed; the record falls back to the declaration name.", declaration.Name, match.Source.PluginId);
            }
        }

        return [ResolveNaming(declaration, match)];
    }

    /// <summary>
    /// 读取命中的观测命名
    /// </summary>
    /// <param name="declaration">能力发现声明</param>
    /// <param name="match">发现命中</param>
    /// <returns>发现族名与目标契约类型全名</returns>
    private (string Family, string? ContractTypeName) ResolveNaming(FurionDiscoveryDeclaration declaration, FurionDiscoveryMatch match)
    {
        if (declaration.Naming is not { } naming)
        {
            return (declaration.Name, ContractTypeName(match));
        }

        try
        {
            return naming(match);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The discovery naming projection '{Declaration}' of plugin '{PluginId}' failed; the record falls back to the declaration name.", declaration.Name, match.Source.PluginId);
            return (declaration.Name, ContractTypeName(match));
        }
    }
}
