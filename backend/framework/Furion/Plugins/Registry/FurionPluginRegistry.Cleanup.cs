// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心的清理与延迟激活
/// </summary>
internal sealed partial class FurionPluginRegistry
{
    /// <summary>
    /// 待重启状态的压缩回收是否已执行
    /// </summary>
    private bool _pendingRestartCompactionIssued;

    /// <summary>
    /// 启动激活前应用待重启升级副本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>仍待下次启动或重新启用的标识</returns>
    private Task<IReadOnlyCollection<string>> ApplyPendingUpgradesAsync(CancellationToken cancellationToken)
        => _pendingUpgrades.ApplyAsync(cancellationToken);

    /// <inheritdoc />
    public async Task ActivatePendingAsync(CancellationToken cancellationToken)
    {
        await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            _trust.EmitSelfLockWarningIfNeeded();
            var restartsAtStart = _ledger.GetRestarts()
                .Select(static restart => (restart.PluginId, restart.Reason))
                .ToHashSet();
            var retainedUpgrades = await ApplyPendingUpgradesAsync(cancellationToken).ConfigureAwait(false);
            var candidates = Snapshot().Where(record => record.State is FurionPluginState.Enabled or FurionPluginState.Failed).ToList();
            var stillFailed = new List<FurionPluginRecord>();
            foreach (var record in FurionPluginDependencyResolver.SortByDependencies(candidates))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_host.GetAssembly(record.PluginId) is not null)
                {
                    continue;
                }

                var retrying = record.State is FurionPluginState.Failed;
                if (retrying)
                {
                    _logger.LogInformation("Retrying failed plugin {PluginId} once at startup. RecordedFailure={Failure}", record.PluginId, record.Failure ?? string.Empty);
                }

                var activated = await ActivateRecordAsync(retrying ? (record with { State = FurionPluginState.Enabled, Failure = null }) : record, cancellationToken);
                if (activated.State is FurionPluginState.Failed)
                {
                    stillFailed.Add(activated);
                }
            }

            foreach (var record in stillFailed)
            {
                _logger.LogWarning(
                    "Plugin {PluginId} was retried once at startup and failed again. RecordedFailure={Failure}. Re-enable it or reinstall the package to retry.",
                    record.PluginId,
                    record.Failure ?? string.Empty);
            }

            await _developerActivator.ActivateAsync(cancellationToken);

            foreach (var restart in _ledger.GetRestarts())
            {
                if (!restartsAtStart.Contains((restart.PluginId, restart.Reason)))
                {
                    continue;
                }

                if (!retainedUpgrades.Contains(restart.PluginId, StringComparer.Ordinal))
                {
                    _ledger.RemoveRestart(restart.PluginId, restart.Reason);
                }
            }

            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task SweepPendingCleanupAsync(CancellationToken cancellationToken)
        => SweepPendingCleanupCoreAsync(periodic: false, cancellationToken);

    /// <summary>
    /// 按周期清扫待清理项
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    internal Task SweepPendingCleanupPeriodicAsync(CancellationToken cancellationToken)
        => SweepPendingCleanupCoreAsync(true, cancellationToken);

    /// <summary>
    /// 清扫待清理项
    /// </summary>
    /// <remarks>
    /// 启动清扫失败时异常向上传递，宿主启动失败。
    /// 周期清扫的目录枚举失败只记录警告并跳过。
    /// </remarks>
    /// <param name="periodic">是否为后台周期清扫</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="IOException">启动清扫无法枚举插件目录时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">启动清扫无法访问插件目录时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task SweepPendingCleanupCoreAsync(bool periodic, CancellationToken cancellationToken)
    {
        var probeAfterSweep = false;
        var reconcileUnloads = await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            var reconcileRequired = RevokeReclaimableUnloadRestarts();

            var retainedUpgrades = _ledger.GetRestarts()
                .Where(static restart => string.Equals(restart.Reason, FurionDefaults.PendingRestartReasonUpgrade, StringComparison.Ordinal))
                .Select(static restart => restart.PluginId)
                .ToHashSet(StringComparer.Ordinal);
            lock (_sync)
            {
                retainedUpgrades.UnionWith(_recoveryOperationPluginIds);
                _recoveryOperationPluginIds = [];
            }
            Dictionary<string, string> installedVersions;
            lock (_sync)
            {
                installedVersions = _records.ToDictionary(static pair => pair.Key, static pair => pair.Value.Manifest.Version, StringComparer.Ordinal);
            }

            FurionStorageSweepResult residue;
            try
            {
                var committed = _storage.SweepCommittedBackups();
                var leftovers = _storage.SweepUpgradeResidue(
                    retainedUpgrades,
                    installedVersions,
                    pluginId => _logger.LogWarning("Kept upgrade backup of plugin {PluginId} for crash recovery because its version cannot be matched to the installed record.", pluginId));
                residue = new FurionStorageSweepResult(
                    committed.Swept + leftovers.Swept,
                    committed.Skipped + leftovers.Skipped,
                    leftovers.Preserved);
                _residueDiagnoser?.RefreshStaleBackupReports();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (!periodic)
                {
                    _logger.LogError(exception, "Plugin residue sweep failed because the plugin directories could not be enumerated. The host refuses to start; fix the directory permissions and restart.");
                    throw;
                }

                _logger.LogWarning(exception, "Plugin residue sweep was skipped for this periodic pass because the plugin directories could not be enumerated; the next pass retries.");
                residue = new FurionStorageSweepResult(0, 0, 0);
            }

            if (residue.Swept > 0 || residue.Skipped > 0)
            {
                _logger.Log(
                    residue.Skipped > 0 ? LogLevel.Warning : LogLevel.Information,
                    "Plugin residue sweep finished: removed={SweptCount}, skipped={SkippedCount}, preserved={PreservedCount}.",
                    residue.Swept,
                    residue.Skipped,
                    residue.Preserved);
            }

            var pendingCleanups = _ledger.GetCleanupEntries();

            foreach (var (pluginId, removeData, removeRecord) in pendingCleanups)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_reclamation.TryGetHandle(pluginId, out var activeTail, out _)
                    && activeTail is { IsCompleted: false })
                {
                    continue;
                }

                if (IsCleanupWaitingForRestart(pluginId))
                {
                    _logger.LogDebug("Deferred cleanup of plugin {PluginId} waits for the pending restart before removing installation files.", pluginId);
                    continue;
                }

                var current = Find(pluginId);
                if (current is not null)
                {
                    var registeredAt = _ledger.GetCleanupRegisteredAt(pluginId);
                    if (!removeRecord || registeredAt is null || current.InstalledAtUtc >= registeredAt)
                    {
                        _ledger.RemoveCleanup(pluginId);
                        _logger.LogInformation("Deferred cleanup of plugin {PluginId} skipped because the plugin was reinstalled.", pluginId);
                        continue;
                    }
                }

                try
                {
                    var auxiliaryRemoved = _reclamation.RemoveAuxiliaryState(pluginId);
                    await _store.DeleteAsync(pluginId, cancellationToken);
                    if (removeRecord)
                    {
                        lock (_sync)
                        {
                            _records.Remove(pluginId);
                        }

                        RefreshMountCaches();
                    }

                    ReleaseNativeLibraries(pluginId);
                    await _storage.DeleteAsync(pluginId, cancellationToken);
                    if (!auxiliaryRemoved)
                    {
                        throw new IOException("Auxiliary plugin state files could not be removed.");
                    }

                    if (removeData && !_reclamation.TryRemoveDataDirectory(pluginId))
                    {
                        throw new IOException("The plugin data directory is still locked.");
                    }

                    _ledger.RemoveCleanup(pluginId);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUnload);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonDisable);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
                    _logger.LogInformation("Deferred cleanup of plugin {PluginId} completed.", pluginId);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var attempts = _ledger.RecordCleanupFailure(pluginId);
                    var pendingRestart = _ledger.GetRestarts().Any(restart => string.Equals(restart.PluginId, pluginId, StringComparison.Ordinal));
                    if (pendingRestart || FurionPluginCleanupProbePolicy.ShouldProbe(attempts))
                    {
                        probeAfterSweep = true;
                    }

                    if (attempts >= _options.PluginHost.MaxCleanupAttempts)
                    {
                        _ledger.AbandonCleanup(pluginId, attempts);
                        _logger.LogCritical(ex, "Deferred cleanup of plugin {PluginId} failed after {Attempts} attempt(s); cleanup is abandoned and will not be retried. Remove the residual files manually.", pluginId, attempts);
                        await _eventBus.PublishAsync(new FurionPluginCleanupAbandonedEvent(pluginId, attempts), cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        _logger.LogWarning(ex, "Deferred cleanup of plugin {PluginId} failed ({Attempts}/{MaxAttempts}); it will be retried.", pluginId, attempts, _options.PluginHost.MaxCleanupAttempts);
                    }
                }
            }

            IReadOnlySet<string> knownInstalls;
            lock (_sync)
            {
                knownInstalls = _records.Keys.ToFrozenSet(StringComparer.Ordinal);
            }

            var retainedInstalls = _ledger.GetCleanupEntries()
                .Select(static entry => entry.PluginId)
                .Concat(_ledger.GetRestarts().Select(static restart => restart.PluginId))
                .ToFrozenSet(StringComparer.Ordinal);
            knownInstalls = knownInstalls
                .Union(retainedInstalls, StringComparer.Ordinal)
                .Union(_store.QuarantinedPluginIds, StringComparer.Ordinal)
                .ToFrozenSet(StringComparer.Ordinal);
            try
            {
                var orphans = _storage.SweepOrphanInstalls(knownInstalls);
                if (orphans.Swept > 0 || orphans.Skipped > 0 || orphans.Unmanifested > 0)
                {
                    _logger.Log(
                        orphans.Skipped > 0 ? LogLevel.Warning : LogLevel.Information,
                        "Plugin orphan install sweep finished: removed={SweptCount}, skipped={SkippedCount}, unmanifested={UnmanifestedCount}.",
                        orphans.Swept,
                        orphans.Skipped,
                        orphans.Unmanifested);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (!periodic)
                {
                    _logger.LogError(exception, "Plugin orphan install sweep failed because the plugin directories could not be enumerated. The host refuses to start; fix the directory permissions and restart.");
                    throw;
                }

                _logger.LogWarning(exception, "Plugin orphan install sweep was skipped for this periodic pass because the plugin directories could not be enumerated; the next pass retries.");
            }

            return reconcileRequired;
        }, cancellationToken).ConfigureAwait(false);

        _ledger.FlushPendingCleanupRemovals();

        if (reconcileUnloads)
        {
            if (!_pendingRestartCompactionIssued)
            {
                _pendingRestartCompactionIssued = true;
                await FurionPluginUnloadCollection.CollectWithCompactionAsync(cancellationToken).ConfigureAwait(false);
            }
            else if (!periodic)
            {
                _ = await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken).ConfigureAwait(false);
            }

            var stillPending = await RunExclusiveAsync(() => Task.FromResult(RevokeReclaimableUnloadRestarts()), cancellationToken).ConfigureAwait(false);
            if (!stillPending)
            {
                _pendingRestartCompactionIssued = false;
            }
        }
        else
        {
            _pendingRestartCompactionIssued = false;
        }

        if (probeAfterSweep && !await FurionPluginUnloadCollection.CollectForProbeAsync(cancellationToken).ConfigureAwait(false) && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("Pending plugin finalizers did not finish within the wait limit; the cleanup sweep retries without another forced collection.");
        }
    }

    /// <summary>
    /// 判断待清理插件是否仍在等宿主重启
    /// </summary>
    /// <remarks>
    /// 等重启的插件安装目录仍被装载上下文或原生库占用。
    /// 此时跳过删除且不计失败次数。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>仍等待重启时返回真</returns>
    private bool IsCleanupWaitingForRestart(string pluginId) =>
        _host.IsQuarantined(pluginId)
        || _host.GetAssembly(pluginId) is not null
        || _ledger.GetRestarts().Any(restart => string.Equals(restart.PluginId, pluginId, StringComparison.Ordinal)
            && restart.Reason is FurionDefaults.PendingRestartReasonUnload or FurionDefaults.PendingRestartReasonDisable);

    /// <summary>
    /// 释放插件安装目录里仍被映射的原生库
    /// </summary>
    /// <remarks>
    /// 装载上下文仍存活时不释放，残留的原生库由待重启收尾。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    private void ReleaseNativeLibraries(string pluginId)
    {
        if (_reclamation.TryGetContext(pluginId, out var contextReference)
            && FurionPluginLoadContextProbe.IsAlive(contextReference))
        {
            return;
        }

        string installPath;
        try
        {
            installPath = _storage.GetInstallPath(pluginId);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return;
        }

        var (_, remaining) = FurionNativeLibraryRelease.Release(installPath);
        if (remaining.Count > 0)
        {
            _logger.LogWarning(
                "Native libraries of plugin {PluginId} stay mapped after release: {Libraries}; a host restart finishes the cleanup.",
                pluginId,
                string.Join(", ", remaining));
        }
    }

    /// <summary>
    /// 撤销装载上下文已回收的卸载待重启条目
    /// </summary>
    /// <remarks>
    /// 只处理卸载原因的条目，其余原因不动。
    /// 未登记装载上下文且插件未被隔离时直接撤销。
    /// </remarks>
    /// <returns>需完整回收才能判定时返回真</returns>
    private bool RevokeReclaimableUnloadRestarts()
    {
        var collectionRequired = false;
        var unloadRestarts = _ledger.GetRestarts()
            .Where(static restart => string.Equals(restart.Reason, FurionDefaults.PendingRestartReasonUnload, StringComparison.Ordinal))
            .ToArray();

        foreach (var restart in unloadRestarts)
        {
            if (!_reclamation.TryGetContext(restart.PluginId, out var contextReference))
            {
                if (_host.IsQuarantined(restart.PluginId))
                {
                    collectionRequired = true;
                    continue;
                }

                _ledger.RemoveRestart(restart.PluginId, FurionDefaults.PendingRestartReasonUnload);
                _residueDiagnoser?.Clear(restart.PluginId);
                _logger.LogInformation("Plugin {PluginId} has no tracked load context; the pending-restart entry is revoked.", restart.PluginId);
                continue;
            }

            if (FurionPluginLoadContextProbe.IsAlive(contextReference))
            {
                collectionRequired = true;
                continue;
            }

            _ledger.RemoveRestart(restart.PluginId, FurionDefaults.PendingRestartReasonUnload);
            _reclamation.RemoveContext(restart.PluginId);
            _residueDiagnoser?.Clear(restart.PluginId);
            _logger.LogInformation("Plugin {PluginId} load context was reclaimed after the bounded reclamation window; the pending-restart entry is revoked.", restart.PluginId);
        }

        return collectionRequired;
    }
}
