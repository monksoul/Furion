// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Development;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心的启停、卸载与清扫分部
/// </summary>
internal sealed partial class FurionPluginRegistry
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            var record = RequireManagedRecord(pluginId);
            if (record.State is FurionPluginState.Enabled)
            {
                return (IReadOnlyList<FurionPluginRecord>)[record];
            }

            return await EnableCoreAsync(pluginId, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        options ??= new FurionDisableOptions();
        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            var record = RequireManagedRecord(pluginId);
            if (record.Manifest.IsSystem && !options.AllowSystem)
            {
                throw FurionPluginOperationException.SystemProtected(pluginId);
            }

            if (record.State is FurionPluginState.Disabled)
            {
                return (IReadOnlyList<FurionPluginRecord>)[record];
            }

            var records = DependencySnapshot();
            var dependents = FurionPluginDependencyResolver.FindDependents(pluginId, records);
            if (!options.Cascade && dependents.Count > 0)
            {
                throw FurionPluginDependencyException.BlockedBy(pluginId, dependents);
            }

            var plan = FurionPluginDependencyResolver.PlanUninstall(pluginId, records, cascade: true);
            foreach (var id in plan.Order)
            {
                if (!_records.TryGetValue(id, out var candidate))
                {
                    throw FurionPluginOperationException.DeveloperSourceNotManageable(id);
                }

                if (candidate.Manifest.IsSystem && !options.AllowSystem)
                {
                    throw FurionPluginOperationException.SystemProtected(id);
                }
            }

            var chain = new List<FurionPluginRecord>();
            foreach (var id in plan.Order)
            {
                chain.AddRange(await DisableCoreAsync(id, cancellationToken));
            }

            return chain;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<IReadOnlyList<FurionPluginRecord>> ReloadAsync(string pluginId, FurionReloadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        options ??= new FurionReloadOptions();
        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            var record = RequireManagedRecord(pluginId);
            if (record.Manifest.IsSystem && !options.AllowSystem)
            {
                throw FurionPluginOperationException.SystemProtected(pluginId);
            }

            if (record.State is not FurionPluginState.Enabled)
            {
                throw FurionPluginOperationException.ReloadNotEnabled(pluginId);
            }

            if (PendingRestarts.Any(restart => string.Equals(restart.PluginId, pluginId, StringComparison.Ordinal)))
            {
                throw FurionPluginOperationException.ReloadPendingRestart(pluginId);
            }

            var dependents = FurionPluginDependencyResolver.FindDependents(pluginId, DependencySnapshot());
            if (dependents.Count > 0)
            {
                throw FurionPluginDependencyException.BlockedBy(pluginId, dependents);
            }

            var version = record.Manifest.Version;
            var contextReference = CaptureLoadContextReference(pluginId);
            await _eventBus.PublishAsync(new FurionPluginReloadingEvent(pluginId, version), cancellationToken);
            _logger.LogInformation("Reloading plugin {PluginId} {Version}.", pluginId, version);

            try
            {
                await DeactivateEntryAsync(record, FurionDiscoveryRetireReason.Disabled, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                await RecoverReloadAsync(record);
                await PublishReloadFailedAsync(pluginId, "The plugin reload was canceled.", CancellationToken.None);
                throw;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (contextReference is not null)
                {
                    _ledger.RegisterRestart(pluginId, version, FurionDefaults.PendingRestartReasonUnload);
                    _ = _reclamation.Schedule(pluginId, version, contextReference, eraseInstall: false, eraseData: false, FurionDefaults.PendingRestartReasonUnload);
                }

                await RecoverReloadAsync(record);
                await PublishReloadFailedAsync(pluginId, ex.Message, CancellationToken.None);
                throw;
            }

            if (contextReference is not null)
            {
                _ = _reclamation.Schedule(pluginId, version, contextReference, eraseInstall: false, eraseData: false, FurionDefaults.PendingRestartReasonUnload);
            }

            _reclamation.TryGetHandle(pluginId, out var reclamationTail, out var unloadedContext);
            if (unloadedContext is null)
            {
                _ = _reclamation.TryGetContext(pluginId, out unloadedContext);
            }
            var deferredSelfRelease = _host is FurionPluginRuntimeHost selfReleasingHost && selfReleasingHost.HasPendingDeferredSelfRelease(pluginId);
            if (!deferredSelfRelease && (reclamationTail is not null || FurionPluginLoadContextProbe.IsAlive(unloadedContext)))
            {
                await using var pause = await _gate.PauseAsync(cancellationToken).ConfigureAwait(false);
                if (reclamationTail is not null)
                {
                    try
                    {
                        await reclamationTail.WaitAsync(s_replacedCopyReclaimWait, cancellationToken).ConfigureAwait(false);
                    }
                    catch (TimeoutException)
                    {
                    }
                }

                if (FurionPluginLoadContextProbe.IsAlive(unloadedContext))
                {
                    await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken).ConfigureAwait(false);
                }
            }

            if (deferredSelfRelease)
            {
                _logger.LogInformation(
                    "Plugin {PluginId} reloaded itself; the previous copy is released by the framework after the initiating request finishes, so the reload continues in place.",
                    pluginId);
            }
            else if (FurionPluginLoadContextProbe.IsAlive(unloadedContext))
            {
                _ledger.RegisterRestart(pluginId, version, FurionDefaults.PendingRestartReasonUnload);

                var replacement = await ActivateRecordAsync(record with { State = FurionPluginState.Enabled, Failure = null }, CancellationToken.None);
                RefreshMountCaches();
                if (replacement.State is FurionPluginState.Enabled)
                {
                    await _eventBus.PublishAsync(new FurionPluginReloadedEvent(pluginId, replacement.Manifest.Version), CancellationToken.None);
                    _logger.LogWarning(
                        "Plugin {PluginId} {Version} was reloaded, but its previous load context is still alive; the replacement is serving and the old context will be released on the next host restart.",
                        pluginId,
                        version);
                    return [replacement];
                }

                await PublishReloadFailedAsync(pluginId, replacement.Failure ?? "The plugin could not be activated after the previous load context stayed alive.", CancellationToken.None);
                return [replacement];
            }

            FurionPluginRecord activated;
            try
            {
                activated = await ActivateRecordAsync(record with { State = FurionPluginState.Enabled, Failure = null }, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await PublishReloadFailedAsync(pluginId, ex.Message, CancellationToken.None);
                throw;
            }

            RefreshMountCaches();
            if (activated.State is FurionPluginState.Enabled)
            {
                await _eventBus.PublishAsync(new FurionPluginReloadedEvent(pluginId, activated.Manifest.Version), CancellationToken.None);
                _logger.LogInformation("Plugin {PluginId} {Version} reloaded.", pluginId, activated.Manifest.Version);
            }
            else
            {
                await PublishReloadFailedAsync(pluginId, activated.Failure ?? "The plugin could not be activated after reload.", CancellationToken.None);
            }

            return (IReadOnlyList<FurionPluginRecord>)[activated];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 重载失败后恢复已停止的插件
    /// </summary>
    /// <param name="record">插件记录</param>
    private async Task RecoverReloadAsync(FurionPluginRecord record)
    {
        if (_host.GetAssembly(record.PluginId) is not null)
        {
            return;
        }

        try
        {
            _ = await ActivateRecordAsync(record with { State = FurionPluginState.Enabled, Failure = null }, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to restore plugin {PluginId} after its reload failed.", record.PluginId);
        }
    }

    /// <summary>
    /// 发布插件重载失败事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="error">失败摘要</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task PublishReloadFailedAsync(string pluginId, string error, CancellationToken cancellationToken)
        => _eventBus.PublishAsync(new FurionPluginReloadFailedEvent(pluginId, error), cancellationToken);

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 启用插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次启用链</returns>
    /// <exception cref="FurionPluginDependencyException">依赖缺失、循环依赖或版本不符时抛出</exception>
    /// <exception cref="FurionPluginOperationException">根前端或管理槽位被占用、插件仍待重启时抛出</exception>
    private async Task<IReadOnlyList<FurionPluginRecord>> EnableCoreAsync(string pluginId, CancellationToken cancellationToken)
    {
        var record = _records[pluginId];
        if (record.State is FurionPluginState.Enabled)
        {
            return [];
        }

        if (_ledger.GetRestarts().Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                && string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUpgrade, StringComparison.Ordinal)))
        {
            await _pendingUpgrades.ApplyForPluginAsync(pluginId, cancellationToken).ConfigureAwait(false);
            record = _records[pluginId];
        }

        await _reclamation.DrainAsync(pluginId, cancellationToken).ConfigureAwait(false);
        if (!RevokeReclaimableRestarts(pluginId))
        {
            var pendingRestart = _ledger.GetRestarts().FirstOrDefault(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
            if (pendingRestart is not null)
            {
                throw FurionPluginOperationException.EnablePendingRestart(pluginId, pendingRestart.Reason);
            }
        }

        if (record.Manifest.MountAt is FurionPluginMountSlot.Root)
        {
            var occupier = ResolveRootMountOccupier(pluginId);
            if (occupier is not null)
            {
                throw FurionPluginOperationException.RootMountOccupied(occupier);
            }
        }

        if (record.Manifest.MountAt is FurionPluginMountSlot.Admin)
        {
            var occupier = ResolveAdminMountOccupier(pluginId);
            if (occupier is not null)
            {
                throw FurionPluginOperationException.AdminMountOccupied(occupier);
            }
        }

        var chain = new List<FurionPluginRecord>();
        var plan = FurionPluginDependencyResolver.PlanInstall(record.Manifest, Find);
        if (plan.Missing.Count > 0)
        {
            throw FurionPluginDependencyException.Missing(pluginId, [.. plan.Missing.Select(missing => missing.ToString())]);
        }

        foreach (var id in plan.Order)
        {
            if (plan.ToEnable.Contains(id))
            {
                chain.AddRange(await EnableCoreAsync(id, cancellationToken));
            }
        }

        var activated = await ActivateRecordAsync(record with { State = FurionPluginState.Enabled, Failure = null }, cancellationToken);
        if (activated.State is FurionPluginState.Enabled)
        {
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUnload);
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonDisable);
            RefreshMountCaches();
            await _eventBus.PublishAsync(new FurionPluginEnabledEvent(pluginId), CancellationToken.None);
        }

        chain.Add(activated);

        return chain;
    }

    /// <summary>
    /// 禁用插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>被禁用的插件记录，已禁用时为空清单</returns>
    /// <exception cref="KeyNotFoundException">插件标识不在记录表时抛出</exception>
    private async Task<IReadOnlyList<FurionPluginRecord>> DisableCoreAsync(string pluginId, CancellationToken cancellationToken)
    {
        var record = _records[pluginId];
        if (record.State is FurionPluginState.Disabled)
        {
            return [];
        }

        var disabledAssembly = _host.GetAssembly(pluginId);
        var contextReference = CreateContextReference(disabledAssembly);
        var deactivated = false;
        ExceptionDispatchInfo? deactivationError = null;
        try
        {
            try
            {
                await DeactivateEntryAsync(record, FurionDiscoveryRetireReason.Disabled, cancellationToken);
                deactivated = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                deactivationError = ExceptionDispatchInfo.Capture(ex);
                if (contextReference is not null)
                {
                    _ledger.RegisterRestart(pluginId, record.Manifest.Version, FurionDefaults.PendingRestartReasonDisable);
                }
            }

            if (deactivationError is null)
            {
                FurionSharedContracts.Remove(pluginId);
                var deactivationDeferred = _ledger.GetRestarts().Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                                                                              && (string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonDisable, StringComparison.Ordinal)
                                                                                  || string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUnload, StringComparison.Ordinal)));

                var disabled = record with { State = FurionPluginState.Disabled, Failure = null };
                try
                {
                    await _store.SaveAsync(disabled, cancellationToken);
                }
                catch
                {
                    _ = await ActivateRecordAsync(record, CancellationToken.None).ConfigureAwait(false);
                    throw;
                }

                lock (_sync)
                {
                    _records[pluginId] = disabled;
                }

                if (!deactivationDeferred
                    && !_ledger.GetRestarts().Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                        && string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUpgrade, StringComparison.Ordinal)))
                {
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUnload);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonDisable);
                }

                RefreshMountCaches();
                await _eventBus.PublishAsync(new FurionPluginDisabledEvent(pluginId), CancellationToken.None);
                return [disabled];
            }
        }
        finally
        {
            disabledAssembly = null;
            if (deactivated || contextReference is not null)
            {
                _ = _reclamation.Schedule(pluginId, record.Manifest.Version, contextReference, eraseInstall: false, eraseData: false, FurionDefaults.PendingRestartReasonDisable);
            }
        }

        deactivationError?.Throw();
        return [];
    }

    /// <summary>
    /// 撤销已可回收的待重启条目
    /// </summary>
    /// <remarks>
    /// 装载上下文已回收或未登记时撤销条目。
    /// 升级条目与仍存活的装载上下文保留并返回假。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>没有仍需等待的条目返回真</returns>
    private bool RevokeReclaimableRestarts(string pluginId)
    {
        foreach (var restart in _ledger.GetRestarts().Where(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)).ToArray())
        {
            if (restart.Reason is not (FurionDefaults.PendingRestartReasonUnload or FurionDefaults.PendingRestartReasonDisable))
            {
                return false;
            }

            if (!_reclamation.TryGetContext(pluginId, out var contextReference))
            {
                _ledger.RemoveRestart(pluginId, restart.Reason);
                continue;
            }

            if (FurionPluginLoadContextProbe.IsAlive(contextReference))
            {
                return false;
            }

            _ledger.RemoveRestart(pluginId, restart.Reason);
            _reclamation.RemoveContext(pluginId);
        }

        return true;
    }

    /// <summary>
    /// 捕获插件当前装载上下文的弱引用
    /// </summary>
    /// <remarks>
    /// 调用方不得跨异步等待持有程序集，否则装载上下文无法回收。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>装载上下文弱引用，无运行时程序集时为空</returns>
    private WeakReference<AssemblyLoadContext>? CaptureLoadContextReference(string pluginId) =>
        CreateContextReference(_host.GetAssembly(pluginId));

    /// <summary>
    /// 取开发者插件的快照
    /// </summary>
    /// <remarks>
    /// 枚举期间注册开发者插件不会抛异常。
    /// </remarks>
    /// <returns>开发者插件记录快照</returns>
    private List<FurionPluginRecord> DeveloperPluginsSnapshot()
    {
        lock (_sync)
        {
            return [.. _developerPlugins];
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 非进程型插件停用失败不影响其余插件，全部停用后抛出首个失败。
    /// 进程型插件停止失败只记录日志，不向上抛出。
    /// </remarks>
    public async Task ShutdownAsync(CancellationToken cancellationToken)
    {
        await RunExclusiveAsync(async () =>
        {
            var externalHost = _externalProcessHost;
            var active = Snapshot().Concat(DeveloperPluginsSnapshot()).Where(record => _host.GetAssembly(record.PluginId) is not null || (externalHost is not null && externalHost.IsRunning(record.PluginId))).ToList();

            if (externalHost is not null)
            {
                foreach (var record in active.Where(static r => r.Manifest.Process is not null))
                {
                    try
                    {
                        await DeactivateEntryAsync(record, FurionDiscoveryRetireReason.Disabled, CancellationToken.None);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning(ex, "Failed to stop external plugin {PluginId} during shutdown; the Job Object will kill it when the host exits.", record.PluginId);
                    }
                }
            }

            ExceptionDispatchInfo? firstFailure = null;
            foreach (var record in FurionPluginDependencyResolver.SortByDependencies([.. active.Where(static r => r.Manifest.Process is null)]).Reverse())
            {
                try
                {
                    await DeactivateEntryAsync(record, FurionDiscoveryRetireReason.Disabled, CancellationToken.None);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    firstFailure ??= ExceptionDispatchInfo.Capture(ex);
                    _logger.LogWarning(ex, "Failed to stop plugin {PluginId} during shutdown; the remaining plugins and the reclamation drain continue.", record.PluginId);
                }
            }

            lock (_sync)
            {
                _developerPlugins.Clear();
            }

            try
            {
                await _reclamation.DrainAsync(null, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Draining plugin reclamations during shutdown failed; the host continues to exit.");
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Draining plugin reclamations during shutdown was canceled; external plugin processes are still stopped.");
            }

            if (externalHost is not null)
            {
                try
                {
                    await externalHost.StopAllAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Stopping all external plugin processes during shutdown failed; the process tree kill safety net still runs when the host exits.");
                }
            }

            firstFailure?.Throw();
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 激活插件并落库状态
    /// </summary>
    /// <param name="record">待激活插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="verifyIntegrity">是否比对安装目录文件哈希，默认真</param>
    /// <returns>激活后的插件记录</returns>
    private Task<FurionPluginRecord> ActivateRecordAsync(FurionPluginRecord record, CancellationToken cancellationToken, bool verifyIntegrity = true)
        => _activation.ActivateAsync(record, cancellationToken, verifyIntegrity);

    /// <summary>
    /// 停用插件并清理事件订阅
    /// </summary>
    /// <remarks>
    /// 进程型插件优雅停止超时后终止整棵进程树。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="reason">退役缘由</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">进程型插件缺少外部进程宿主时抛出</exception>
    private async Task DeactivateEntryAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason, CancellationToken cancellationToken)
    {
        if (record.Manifest.Process is not null)
        {
            var externalHost = _externalProcessHost ?? throw new InvalidOperationException("FurionExternalProcessHost is not registered; process plugins cannot be activated.");
            await externalHost.DeactivateAsync(record, cancellationToken);
        }
        else
        {
            await _host.DeactivateAsync(record, reason, cancellationToken);
        }
        await _eventBus.RemoveAllAsync(record.PluginId).ConfigureAwait(false);
        if (record.Manifest.Shape is not FurionPluginShape.Frontend)
        {
            FurionMetrics.PluginDeactivated.Add(1);
        }

        await _eventBus.PublishAsync(new FurionPluginDeactivatedEvent(record.PluginId), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// 进程型插件意外退出收尾
    /// </summary>
    /// <remarks>
    /// 只有启用状态的记录会转为 <see cref="FurionPluginState.Failed" />。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="exitCode">退出码</param>
    private async Task OnExternalProcessUnexpectedExitAsync(string pluginId, int exitCode)
    {
        FurionPluginRecord? failed = null;
        try
        {
            using var gateTimeout = new CancellationTokenSource(s_unexpectedExitGateWaitTimeout);
            var settled = await RunExclusiveAsync(async () =>
            {
                lock (_sync)
                {
                    if (!_records.TryGetValue(pluginId, out var current) || current.State is not FurionPluginState.Enabled)
                    {
                        return false;
                    }

                    failed = current with { State = FurionPluginState.Failed, Failure = FurionPluginOperationException.ProcessUnexpectedExit(pluginId, exitCode).Message };
                    _records[pluginId] = failed;
                }

                await PersistSafelyAsync(failed, _store, _logger, CancellationToken.None);
                _externalProcessHost?.ForgetEntry(pluginId);
                RefreshMountCaches();
                return true;
            }, gateTimeout.Token).ConfigureAwait(false);

            if (!settled)
            {
                return;
            }

            FurionMetrics.ExternalProcessCrashed.Add(1);
            FurionSharedContracts.Remove(pluginId);
            await _eventBus.RemoveAllAsync(pluginId).ConfigureAwait(false);
            await FurionWatchdogObservation.QuarantinedAsync(pluginId, FurionDefaults.PluginProcessUnexpectedExitCode, FurionDefaults.WatchdogStartupPhase);
            await _eventBus.PublishAsync(new FurionPluginFailedEvent(pluginId, failed?.Failure ?? string.Empty, FurionDefaults.PluginProcessUnexpectedExitCode), CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to settle unexpected exit of external plugin {PluginId}.", pluginId);
        }
    }

    /// <inheritdoc />
    public async Task ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(licenseDocument);
        await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            if (!_records.ContainsKey(pluginId))
            {
                throw new FurionPluginNotFoundException(pluginId);
            }

            return await ProvisionLicenseCoreAsync(pluginId, licenseDocument, cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 落盘插件许可文件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="licenseDocument">许可文档</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>落盘成功返回真</returns>
    private async Task<bool> ProvisionLicenseCoreAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken)
    {
        var environment = _environment;
        var path = FurionLicenseVerifier.GetLicensePath(_options, environment, pluginId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tempPath = path + ".tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, licenseDocument, cancellationToken);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Failed to delete the temporary license file of plugin {PluginId}.", pluginId);
            }
        }

        _logger.LogInformation("Provisioned license for plugin {PluginId}.", pluginId);
        return true;
    }

    /// <inheritdoc />
    FurionOptions IFurionPluginActivationContext.Options => _options;

    /// <inheritdoc />
    IHostEnvironment IFurionPluginActivationContext.Environment => _environment;

    /// <inheritdoc />
    IFurionPluginStore IFurionPluginActivationContext.Store => _store;

    /// <inheritdoc />
    IFurionPluginHost IFurionPluginActivationContext.Host => _host;

    /// <inheritdoc />
    FurionExternalProcessHost? IFurionPluginActivationContext.ExternalProcessHost => _externalProcessHost;

    /// <inheritdoc />
    FurionPluginReclaimer IFurionPluginActivationContext.Reclaimer => _reclaimer;

    /// <inheritdoc />
    void IFurionPluginActivationContext.SetRecord(FurionPluginRecord record)
    {
        lock (_sync)
        {
            _records[record.PluginId] = record;
        }
    }

    /// <inheritdoc />
    void IFurionPluginActivationContext.RefreshMountCaches() => RefreshMountCaches();

    /// <inheritdoc />
    void IFurionPluginActivationContext.RegisterPendingRestart(string pluginId, string version, string reason) => _ledger.RegisterRestart(pluginId, version, reason);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识、版本或装载上下文弱引用为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或版本为空或只含空白时抛出</exception>
    void IFurionPluginActivationContext.ScheduleReclamation(string pluginId, string version, WeakReference<AssemblyLoadContext> loadContextReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(loadContextReference);
        _ = _reclamation.Schedule(pluginId, version, loadContextReference, eraseInstall: false, eraseData: false, FurionDefaults.PendingRestartReasonUnload);
    }

    /// <inheritdoc />
    bool IFurionDeveloperPluginRegistryView.ContainsKnownPlugin(string pluginId)
    {
        lock (_sync)
        {
            return _records.ContainsKey(pluginId)
                || _developerPlugins.Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
        }
    }

    /// <inheritdoc />
    void IFurionDeveloperPluginRegistryView.AddDeveloperPlugin(FurionPluginRecord record)
    {
        lock (_sync)
        {
            _developerPlugins.Add(record);
        }
    }

    /// <inheritdoc />
    void IFurionDeveloperPluginRegistryView.RefreshMountCaches() => RefreshMountCaches();

    /// <inheritdoc />
    Task IFurionPluginActivationContext.HandleExternalProcessUnexpectedExitAsync(string pluginId, int exitCode)
        => OnExternalProcessUnexpectedExitAsync(pluginId, exitCode);
}
