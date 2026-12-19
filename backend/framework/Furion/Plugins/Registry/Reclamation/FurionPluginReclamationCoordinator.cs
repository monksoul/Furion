// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件卸载后的回收协调
/// </summary>
/// <remarks>
/// 同一插件的回收尾任务串行，不同插件可并行。
/// 回收在后台线程执行，不占用卸载调用栈。
/// 文件清理失败登记到待清理台账，由周期清扫重试。
/// </remarks>
internal sealed class FurionPluginReclamationCoordinator
{
    /// <summary>
    /// 插件存储
    /// </summary>
    private readonly IFurionPluginStorage _storage;

    /// <summary>
    /// 文件回收器
    /// </summary>
    private readonly FurionPluginReclaimer _reclaimer;

    /// <summary>
    /// 残留诊断器
    /// </summary>
    private readonly FurionPluginResidueDiagnoser? _residueDiagnoser;

    /// <summary>
    /// 待重启与待清理台账
    /// </summary>
    private readonly FurionPendingLedger _ledger;

    /// <summary>
    /// 宿主选项
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 按插件标识读取记录
    /// </summary>
    private readonly Func<string, FurionPluginRecord?> _find;

    /// <summary>
    /// 在变更锁内执行清理
    /// </summary>
    private readonly Func<Func<Task<bool>>, CancellationToken, Task<bool>> _runExclusive;

    /// <summary>
    /// 当前执行上下文是否已持有变更锁
    /// </summary>
    private readonly Func<bool> _gateHeld;

    /// <summary>
    /// 按插件标识读取未完成的自停用延迟释放任务
    /// </summary>
    private readonly Func<string, Task?>? _pendingSelfRelease;

    /// <summary>
    /// 回收状态同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 按插件标识记录在飞回收尾任务
    /// </summary>
    private readonly Dictionary<string, Task> _tails = new(StringComparer.Ordinal);

    /// <summary>
    /// 按插件标识记录已卸载装载上下文弱引用
    /// </summary>
    private readonly Dictionary<string, WeakReference<AssemblyLoadContext>> _contexts = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化回收协调器
    /// </summary>
    /// <param name="storage">插件存储</param>
    /// <param name="reclaimer">文件回收器</param>
    /// <param name="residueDiagnoser">残留诊断器，可为空</param>
    /// <param name="ledger">待重启与待清理台账</param>
    /// <param name="options">宿主选项</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="find">按插件标识读取记录</param>
    /// <param name="runExclusive">在变更锁内执行清理</param>
    /// <param name="gateHeld">当前执行上下文是否已持有变更锁</param>
    /// <param name="pendingSelfRelease">按插件标识读取未完成的自停用延迟释放任务，默认空</param>
    /// <exception cref="ArgumentNullException">除残留诊断器与自停用延迟释放委托外任一参数为空时抛出</exception>
    public FurionPluginReclamationCoordinator(
        IFurionPluginStorage storage,
        FurionPluginReclaimer reclaimer,
        FurionPluginResidueDiagnoser? residueDiagnoser,
        FurionPendingLedger ledger,
        FurionOptions options,
        IHostEnvironment environment,
        ILogger logger,
        Func<string, FurionPluginRecord?> find,
        Func<Func<Task<bool>>, CancellationToken, Task<bool>> runExclusive,
        Func<bool> gateHeld,
        Func<string, Task?>? pendingSelfRelease = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(reclaimer);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(runExclusive);
        ArgumentNullException.ThrowIfNull(gateHeld);
        _storage = storage;
        _reclaimer = reclaimer;
        _residueDiagnoser = residueDiagnoser;
        _ledger = ledger;
        _options = options;
        _environment = environment;
        _logger = logger;
        _find = find;
        _runExclusive = runExclusive;
        _gateHeld = gateHeld;
        _pendingSelfRelease = pendingSelfRelease;
    }

    /// <summary>
    /// 登记一次后台回收
    /// </summary>
    /// <remarks>
    /// 同一插件的多次卸载按登记顺序串行回收。
    /// 调用方令牌不参与回收，回收自带时间上限。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本，待重启清单登记用</param>
    /// <param name="contextReference">装载上下文弱引用，进程内运行时插件非空</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="pendingRestartReason">当场未回收时登记的待重启原因</param>
    /// <param name="clearCleanupOnSuccess">回收成功后是否清除待清理条目，默认假</param>
    public Task Schedule(string pluginId, string version, WeakReference<AssemblyLoadContext>? contextReference, bool eraseInstall, bool eraseData, string pendingRestartReason, bool clearCleanupOnSuccess = false)
    {
        Task tail;
        lock (_sync)
        {
            tail = _tails.TryGetValue(pluginId, out var previous)
                ? RunAfter(previous, pluginId, version, contextReference, eraseInstall, eraseData, pendingRestartReason, clearCleanupOnSuccess)
                : StartDetached(pluginId, version, contextReference, eraseInstall, eraseData, pendingRestartReason, clearCleanupOnSuccess);
            _tails[pluginId] = tail;
            if (contextReference is not null)
            {
                _contexts[pluginId] = contextReference;
            }
        }

        _ = tail.ContinueWith(_ => ReleaseSlot(pluginId, tail), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return tail;
    }

    /// <summary>
    /// 读取在飞回收尾任务与装载上下文弱引用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="tail">在飞的回收尾任务，无在飞回收为空</param>
    /// <param name="contextReference">已卸载装载上下文弱引用，没有记录时为空</param>
    /// <returns>有在飞回收返回真</returns>
    public bool TryGetHandle(string pluginId, out Task? tail, out WeakReference<AssemblyLoadContext>? contextReference)
    {
        lock (_sync)
        {
            if (_tails.TryGetValue(pluginId, out var found))
            {
                tail = found;
                _contexts.TryGetValue(pluginId, out contextReference);
                return true;
            }
        }

        tail = null;
        contextReference = null;
        return false;
    }

    /// <summary>
    /// 读取已卸载装载上下文弱引用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contextReference">已卸载装载上下文弱引用，没有记录时为空</param>
    /// <returns>登记过上下文返回真</returns>
    public bool TryGetContext(string pluginId, out WeakReference<AssemblyLoadContext>? contextReference)
    {
        lock (_sync)
        {
            if (_contexts.TryGetValue(pluginId, out var found))
            {
                contextReference = found;
                return true;
            }
        }

        contextReference = null;
        return false;
    }

    /// <summary>
    /// 移除已卸载装载上下文弱引用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    public void RemoveContext(string pluginId)
    {
        lock (_sync)
        {
            _contexts.Remove(pluginId);
        }
    }

    /// <summary>
    /// 等待在飞的后台回收结束
    /// </summary>
    /// <remarks>
    /// 装回插件前按插件等待，宿主停止时等待全部。
    /// </remarks>
    /// <param name="pluginId">插件标识，空表示全部</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task DrainAsync(string? pluginId, CancellationToken cancellationToken)
    {
        Task[] pending;
        lock (_sync)
        {
            if (pluginId is null)
            {
                pending = [.. _tails.Values];
            }
            else if (_tails.TryGetValue(pluginId, out var tail))
            {
                pending = [tail];
            }
            else
            {
                pending = [];
            }
        }

        if (pending.Length > 0)
        {
            await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (pluginId is not null
            && _ledger.GetCleanups().Contains(pluginId, StringComparer.Ordinal)
            && _find(pluginId) is null)
        {
            if (_gateHeld())
            {
                await DeleteDeferredCleanupAsync(pluginId, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _ = await _runExclusive(() => DeleteDeferredCleanupAsync(pluginId, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 尽力登记待清理插件
    /// </summary>
    /// <remarks>
    /// 写入失败只记日志，不阻断卸载。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="removeData">是否一并删除插件数据目录，默认假</param>
    /// <param name="removeRecord">是否一并删除持久化插件记录，默认假</param>
    public void RegisterCleanup(string pluginId, bool removeData = false, bool removeRecord = false)
    {
        try
        {
            _ledger.RegisterCleanup(pluginId, removeData, removeRecord);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to register deferred cleanup for plugin {PluginId}; residual files may need manual removal after restart.", pluginId);
        }
    }

    /// <summary>
    /// 尝试删除插件数据目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已删除或无需删除返回真，其余返回假</returns>
    /// <exception cref="ArgumentException">插件标识非法或解析到数据目录之外时抛出</exception>
    public bool TryRemoveDataDirectory(string pluginId) => _reclaimer.TryRemoveDataDirectory(pluginId);

    /// <summary>
    /// 尽力删除插件的辅助状态文件
    /// </summary>
    /// <remarks>
    /// 辅助文件删除失败不阻断卸载，由待清理清扫重试。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>全部删除成功返回真，任一失败返回假</returns>
    public bool RemoveAuxiliaryState(string pluginId)
    {
        var removed = true;
        try
        {
            FurionPackageIntegrity.Remove(_options, _environment, pluginId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to delete the integrity record of plugin {PluginId}; the periodic cleanup sweep will retry it.", pluginId);
            removed = false;
        }

        try
        {
            FurionLicenseVerifier.Remove(_options, _environment, pluginId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to delete the license file of plugin {PluginId}; the periodic cleanup sweep will retry it.", pluginId);
            removed = false;
        }

        try
        {
            _storage.DiscardPendingUpgrade(pluginId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to discard the staged upgrade of plugin {PluginId}; the periodic cleanup sweep will retry it.", pluginId);
            removed = false;
        }

        return removed;
    }

    /// <summary>
    /// 删除一条待清理插件目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>无需删除或删除成功返回真，其余返回假</returns>
    private async Task<bool> DeleteDeferredCleanupAsync(string pluginId, CancellationToken cancellationToken)
    {
        var cleanup = _ledger.GetCleanupEntries().FirstOrDefault(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
        if (cleanup.PluginId is null)
        {
            return true;
        }

        if (cleanup.RemoveRecord || _find(pluginId) is not null)
        {
            return false;
        }

        try
        {
            await _storage.DeleteAsync(pluginId, cancellationToken).ConfigureAwait(false);
            if (cleanup.RemoveData && !TryRemoveDataDirectory(pluginId))
            {
                _logger.LogWarning(
                    "Deferred cleanup of plugin {PluginId} removed the installation directory but could not remove its data directory; the cleanup entry stays queued.",
                    pluginId);
                return false;
            }

            _ledger.RemoveCleanup(pluginId);
            _logger.LogInformation("Deferred cleanup of plugin {PluginId} completed during the reclamation drain.", pluginId);
            return true;
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Deferred cleanup of plugin {PluginId} was canceled during the reclamation drain; it stays queued.", pluginId);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Deferred cleanup of plugin {PluginId} failed during the reclamation drain; it stays queued.", pluginId);
            return false;
        }
    }

    /// <summary>
    /// 等前一次回收结束再启动本次回收
    /// </summary>
    /// <param name="previous">前一次回收尾任务</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="contextReference">装载上下文弱引用</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="pendingRestartReason">当场未回收时登记的待重启原因</param>
    /// <param name="clearCleanupOnSuccess">回收成功后是否清除待清理条目</param>
    private async Task RunAfter(Task previous, string pluginId, string version, WeakReference<AssemblyLoadContext>? contextReference, bool eraseInstall, bool eraseData, string pendingRestartReason, bool clearCleanupOnSuccess)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch (Exception)
        {
        }

        await StartDetached(pluginId, version, contextReference, eraseInstall, eraseData, pendingRestartReason, clearCleanupOnSuccess).ConfigureAwait(false);
    }

    /// <summary>
    /// 脱离卸载调用栈启动后台回收
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="contextReference">装载上下文弱引用</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="pendingRestartReason">当场未回收时登记的待重启原因</param>
    /// <param name="clearCleanupOnSuccess">回收成功后是否清除待清理条目</param>
    private Task StartDetached(string pluginId, string version, WeakReference<AssemblyLoadContext>? contextReference, bool eraseInstall, bool eraseData, string pendingRestartReason, bool clearCleanupOnSuccess)
    {
        var executionFlow = ExecutionContext.SuppressFlow();
        try
        {
            return Task.Run(() => ReclaimDetachedAsync(pluginId, version, contextReference, eraseInstall, eraseData, pendingRestartReason, clearCleanupOnSuccess), CancellationToken.None);
        }
        finally
        {
            executionFlow.Undo();
        }
    }

    /// <summary>
    /// 后台回收一个插件并在结束后回写状态
    /// </summary>
    /// <remarks>
    /// 回收异常只记日志，不产生未观察异常，也不影响同插件后续回收。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="contextReference">装载上下文弱引用</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="pendingRestartReason">当场未回收时登记的待重启原因</param>
    /// <param name="clearCleanupOnSuccess">回收成功后是否清除待清理条目</param>
    private async Task ReclaimDetachedAsync(string pluginId, string version, WeakReference<AssemblyLoadContext>? contextReference, bool eraseInstall, bool eraseData, string pendingRestartReason, bool clearCleanupOnSuccess)
    {
        try
        {
            if (contextReference is null)
            {
                await ReclaimWithoutContextAsync(pluginId, version, eraseInstall, eraseData, clearCleanupOnSuccess, CancellationToken.None).ConfigureAwait(false);
                return;
            }

            await WaitForPendingSelfReleaseAsync(pluginId).ConfigureAwait(false);
            var outcome = await _reclaimer.ReclaimAsync(pluginId, contextReference, eraseInstall, eraseData, CancellationToken.None).ConfigureAwait(false);
            ApplyFileOutcome(pluginId, version, outcome, eraseInstall, eraseData);

            if (outcome == FurionReclamationOutcome.ContextNotReclaimed && !contextReference.TryGetTarget(out _))
            {
                if (eraseInstall)
                {
                    outcome = await _reclaimer.ReclaimImmediatelyAsync(pluginId, eraseData, CancellationToken.None).ConfigureAwait(false);
                }
                else if (eraseData)
                {
                    outcome = TryRemoveDataDirectory(pluginId)
                        ? FurionReclamationOutcome.Removed
                        : FurionReclamationOutcome.Timeout;
                }
                else
                {
                    outcome = FurionReclamationOutcome.Removed;
                }

                ApplyFileOutcome(pluginId, version, outcome, eraseInstall, eraseData);
            }

            if (outcome == FurionReclamationOutcome.ContextNotReclaimed)
            {
                FurionPluginResidueReport? report = null;
                if (_residueDiagnoser is not null)
                {
                    report = await _residueDiagnoser.RecordUnloadRestartPendingAsync(pluginId, contextReference, CancellationToken.None).ConfigureAwait(false);
                }

                if (report is null || report.Status != FurionPluginResidueStatus.Clean)
                {
                    if (IsCoveredByPendingUpgrade(pluginId, pendingRestartReason))
                    {
                        _logger.LogDebug("Plugin {PluginId} already has a staged upgrade waiting for a host restart; the redundant {Reason} entry is not recorded.", pluginId, pendingRestartReason);
                    }
                    else
                    {
                        _ledger.RegisterRestart(pluginId, version, pendingRestartReason);
                    }

                    var abandonedPhases = FurionAbandonedCallbackRegistry.GetPhases(pluginId);
                    if (abandonedPhases.Count > 0)
                    {
                        _logger.LogWarning("Plugin {PluginId} had a lifecycle callback abandoned at {Phases}; the abandoned callback itself keeps the load context alive, so a host restart is required.", pluginId, string.Join(", ", abandonedPhases));
                    }

                    if (report is null)
                    {
                        _logger.LogWarning("Plugin {PluginId} was deactivated and removed, but its load context stayed alive past the bounded reclamation window; a host restart finishes the cleanup.", pluginId);
                    }
                    else
                    {
                        _logger.LogDebug("Plugin {PluginId} reclamation ended with a restart-pending report; the residue diagnoser recorded the detailed cause.", pluginId);
                    }
                }
                else if (eraseInstall)
                {
                    var cleanupOutcome = await _reclaimer.ReclaimImmediatelyAsync(pluginId, eraseData, CancellationToken.None).ConfigureAwait(false);
                    ApplyFileOutcome(pluginId, version, cleanupOutcome, eraseInstall: true, eraseData);
                    if (clearCleanupOnSuccess && cleanupOutcome == FurionReclamationOutcome.Removed)
                    {
                        _ledger.RemoveCleanup(pluginId);
                    }
                }

                return;
            }

            if (_residueDiagnoser is not null)
            {
                await _residueDiagnoser.DiagnoseHotUnloadAsync(pluginId, contextReference, collectGarbage: false, cancellationToken: CancellationToken.None).ConfigureAwait(false);
            }

            if (clearCleanupOnSuccess && outcome is FurionReclamationOutcome.Removed or FurionReclamationOutcome.NothingToRemove)
            {
                _ledger.RemoveCleanup(pluginId);
            }
        }
        catch (OperationCanceledException)
        {
            ApplyFileOutcome(pluginId, version, FurionReclamationOutcome.Timeout, eraseInstall, eraseData);
            _logger.LogDebug("Background reclamation of plugin {PluginId} was canceled; file cleanup is deferred to the periodic sweeper.", pluginId);
        }
        catch (Exception ex)
        {
            ApplyFileOutcome(pluginId, version, FurionReclamationOutcome.Timeout, eraseInstall, eraseData);
            _logger.LogError(ex, "Background reclamation of plugin {PluginId} failed; file cleanup is deferred to the periodic sweeper.", pluginId);
        }
        finally
        {
            if (contextReference is not null && !FurionPluginLoadContextProbe.IsAlive(contextReference))
            {
                var wasCurrentContext = false;
                lock (_sync)
                {
                    if (_contexts.TryGetValue(pluginId, out var current) && ReferenceEquals(current, contextReference))
                    {
                        _contexts.Remove(pluginId);
                        wasCurrentContext = true;
                    }
                }

                if (wasCurrentContext)
                {
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUnload);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonDisable);
                }
            }
        }
    }

    /// <summary>
    /// 回收无装载上下文的插件并尝试删除文件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="clearCleanupOnSuccess">回收成功后是否清除待清理条目</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ReclaimWithoutContextAsync(string pluginId, string version, bool eraseInstall, bool eraseData, bool clearCleanupOnSuccess, CancellationToken cancellationToken)
    {
        if (eraseInstall)
        {
            var outcome = await _reclaimer.ReclaimImmediatelyAsync(pluginId, eraseData, cancellationToken).ConfigureAwait(false);
            ApplyFileOutcome(pluginId, version, outcome, eraseInstall: true, eraseData);
            if (clearCleanupOnSuccess && outcome == FurionReclamationOutcome.Removed)
            {
                _ledger.RemoveCleanup(pluginId);
            }
        }
        else if (eraseData && !_reclaimer.TryRemoveDataDirectory(pluginId))
        {
            RegisterCleanup(pluginId, removeData: true);
        }

        if (_residueDiagnoser is not null)
        {
            await _residueDiagnoser.DiagnoseHotUnloadAsync(pluginId, contextReference: null, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 等待插件未完成的自停用延迟释放
    /// </summary>
    /// <remarks>
    /// 等待上限取 <see cref="FurionPluginHostOptions.UnloadTimeout" />，超出上限后继续回收。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    private async Task WaitForPendingSelfReleaseAsync(string pluginId)
    {
        if (_pendingSelfRelease?.Invoke(pluginId) is not { } pending)
        {
            return;
        }

        try
        {
            await pending.WaitAsync(_options.PluginHost.UnloadTimeout, CancellationToken.None).ConfigureAwait(false);
            _logger.LogDebug("The deferred self release of plugin {PluginId} finished before its reclamation window started.", pluginId);
        }
        catch (TimeoutException)
        {
            _logger.LogDebug("The deferred self release of plugin {PluginId} did not finish within the reclamation window; reclamation continues.", pluginId);
        }
    }

    /// <summary>
    /// 判断这次待重启登记是否已被升级条目覆盖
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">本次准备登记的原因</param>
    /// <returns>已由升级条目覆盖返回真</returns>
    private bool IsCoveredByPendingUpgrade(string pluginId, string reason)
    {
        if (!string.Equals(reason, FurionDefaults.PendingRestartReasonUnload, StringComparison.Ordinal))
        {
            return false;
        }

        return _ledger.GetRestarts().Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
            && string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUpgrade, StringComparison.Ordinal));
    }

    /// <summary>
    /// 移除已结束的回收尾任务记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="tail">已结束的回收尾任务</param>
    private void ReleaseSlot(string pluginId, Task tail)
    {
        lock (_sync)
        {
            if (_tails.TryGetValue(pluginId, out var current) && ReferenceEquals(current, tail))
            {
                _tails.Remove(pluginId);
            }
        }
    }

    /// <summary>
    /// 按文件回收结果决定待重启原因
    /// </summary>
    /// <remarks>
    /// 装载上下文未回收才需要重启。目录被占用由周期清扫重试，不需要重启。
    /// </remarks>
    /// <param name="outcome">回收结果</param>
    /// <returns>待重启原因，不需要重启时为空</returns>
    internal static string? RestartReasonForFileOutcome(FurionReclamationOutcome outcome) => outcome == FurionReclamationOutcome.ContextNotReclaimed
        ? FurionDefaults.PendingRestartReasonUnload
        : null;

    /// <summary>
    /// 按回收结果登记清理清单或待重启
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="outcome">回收结果</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    private void ApplyFileOutcome(string pluginId, string version, FurionReclamationOutcome outcome, bool eraseInstall, bool eraseData)
    {
        if (!eraseInstall)
        {
            if (eraseData && outcome != FurionReclamationOutcome.Removed)
            {
                RegisterCleanup(pluginId, removeData: true);
            }

            return;
        }

        if (outcome == FurionReclamationOutcome.Removed)
        {
            _logger.LogInformation("Files of uninstalled plugin {PluginId} removed; any cleanup entry stays until the persisted record removal is confirmed.", pluginId);
            return;
        }

        RegisterCleanup(pluginId, eraseData);
        if (RestartReasonForFileOutcome(outcome) is { } restartReason)
        {
            _ledger.RegisterRestart(pluginId, version, restartReason);
        }

        if (outcome == FurionReclamationOutcome.Timeout)
        {
            _logger.LogWarning("Files of uninstalled plugin {PluginId} remained after the bounded reclamation window; cleanup is deferred to the periodic sweeper and no host restart is required for the file lock.", pluginId);
        }
    }
}
