// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心的安装、升级与回滚分部
/// </summary>
internal sealed partial class FurionPluginRegistry
{
    /// <summary>
    /// 安装插件
    /// </summary>
    /// <remarks>
    /// 特权标识与特权挂载槽在安装期按分发通道与配置受信作者判定，与是否启用无关。
    /// 升级激活失败回滚到旧版，新装激活失败不回滚且记录停在失败态。
    /// 覆盖安装会停用旧实例。
    /// </remarks>
    /// <param name="package">zip 包流</param>
    /// <param name="options">安装选项</param>
    /// <param name="chain">当前安装链，检测循环依赖</param>
    /// <param name="rollbacks">事务回滚动作清单，安装任一步失败时按逆序执行</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次落地的插件记录，依赖在前</returns>
    /// <exception cref="ArgumentNullException">回滚动作清单为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包非法、清单校验失败、签名不符或超限时抛出</exception>
    /// <exception cref="FurionPluginOperationException">标识或挂载槽被保留、降级被拒、受信不通过或激活失败时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">依赖缺失、循环依赖、依赖禁用或版本不符时抛出</exception>
    /// <exception cref="FurionPluginVersionException">清单声明的目标 Furion 版本或目标框架与当前宿主不兼容时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task<IReadOnlyList<FurionPluginRecord>> InstallCoreAsync(Stream package, FurionInstallOptions options, List<string>? chain, List<Func<Task>> rollbacks, CancellationToken cancellationToken)
    {
        chain ??= [];
        ArgumentNullException.ThrowIfNull(rollbacks);
        MemoryStream buffer;
        if (package is MemoryStream alreadyBuffered)
        {
            alreadyBuffered.Position = 0;
            buffer = alreadyBuffered;
        }
        else
        {
            buffer = await FurionPluginInstallationSupport.CopyPackageAsync(package, _options.PluginHost.MaxPackageSizeBytes, cancellationToken).ConfigureAwait(false);
        }
        using var bufferOwner = package is MemoryStream ? null : buffer;
        CheckPackageSize(buffer.Length);
        await using var zip = FurionPluginPackageReader.OpenArchive(buffer);
        var manifest = FurionPluginPackageReader.ReadManifest(zip);
        var existingRecord = Find(manifest.Id);
        if (existingRecord is not null && existingRecord.Manifest.IsSystem && !options.AllowSystem)
        {
            throw FurionPluginOperationException.SystemProtected(manifest.Id);
        }
        if (manifest.Signature is not null)
        {
            await _trust.VerifySignatureAsync(zip, manifest, manifest.Signature, cancellationToken);
        }
        var channelTrusted = options.ChannelTrusted;
        var trustStatus = _trust.Evaluate(manifest, channelTrusted, options.AllowUnsigned);

        FurionPluginHostVersion.EnsureCompatible(manifest.Id, manifest.TargetFurionVersion);

        await FurionPluginInstallationSupport.ValidateLocalizationOverlaysAsync(zip, manifest, cancellationToken).ConfigureAwait(false);
        FurionPluginPackageReader.ValidateContentFiles(zip, manifest);

        var authorTrusted = _trust.IsConfigTrustedAuthor(manifest);

        if (manifest.Id == FurionDefaults.BrainId)
        {
            throw FurionPluginOperationException.IdReserved();
        }

        if (manifest.Id.StartsWith(FurionDefaults.OfficialIdPrefix, StringComparison.Ordinal) && !channelTrusted && !authorTrusted)
        {
            if (!options.OverrideReservedIdentity)
            {
                throw FurionPluginOperationException.IdReservedPrefix(manifest.Id);
            }

            await _trust.AuditReservedIdentityOverrideAsync(manifest, FurionReservedIdentityDenial.ReservedPrefix, channelTrusted, authorTrusted, options, cancellationToken);
        }

        var cycleIndex = chain.IndexOf(manifest.Id);
        if (cycleIndex >= 0)
        {
            throw FurionPluginDependencyException.Cycle([.. chain.Skip(cycleIndex), manifest.Id]);
        }

        if (manifest.MountAt is FurionPluginMountSlot.Root or FurionPluginMountSlot.Admin && !_trust.IsPrivilegedMountSlotTrusted(channelTrusted, authorTrusted))
        {
            if (!options.OverrideReservedIdentity)
            {
                throw FurionPluginOperationException.IdReservedMountSlot(manifest.Id, manifest.MountAt);
            }

            await _trust.AuditReservedIdentityOverrideAsync(manifest, FurionReservedIdentityDenial.ReservedMountSlot, channelTrusted, authorTrusted, options, cancellationToken);
        }

        if (manifest.MountAt is FurionPluginMountSlot.Root && options.ActivateAfterInstall)
        {
            var occupier = ResolveRootMountOccupier(manifest.Id);
            if (occupier is not null)
            {
                throw FurionPluginOperationException.RootMountOccupied(occupier);
            }
        }

        if (manifest.MountAt is FurionPluginMountSlot.Admin && options.ActivateAfterInstall)
        {
            var occupier = ResolveAdminMountOccupier(manifest.Id);
            if (occupier is not null)
            {
                throw FurionPluginOperationException.AdminMountOccupied(occupier);
            }
        }

        chain.Add(manifest.Id);
        var results = new List<FurionPluginRecord>();
        ExceptionDispatchInfo? installError = null;
        string? committedBackupId = null;
        Task? reclamationTail = null;
        WeakReference<AssemblyLoadContext>? unloadedContext = null;
        try
        {
            var plan = FurionPluginDependencyResolver.PlanInstall(manifest, FindActive);
            if (plan.Missing.Count > 0 && !options.AutoInstallDependencies)
            {
                throw FurionPluginDependencyException.Missing(manifest.Id, [.. plan.Missing.Select(missing => missing.ToString())]);
            }

            if (plan.ToEnable.Count > 0 && !options.AutoEnableDependencies)
            {
                throw FurionPluginDependencyException.Disabled(manifest.Id, plan.ToEnable);
            }

            foreach (var dependency in plan.Missing)
            {
                var catalog = _catalog ?? throw FurionPluginDependencyException.Missing(manifest.Id, [dependency.ToString()]);
                await using var dependencyPackage = await catalog.OpenPackageAsync(dependency.Id, cancellationToken) ?? throw FurionPluginDependencyException.Missing(manifest.Id, [dependency.ToString()]);
                var dependencyManifest = FurionPluginPackageReader.ReadManifest(dependencyPackage);
                var dependencyVersion = FurionSemanticVersion.Parse(dependencyManifest.Version);
                if (!dependency.IsSatisfiedBy(dependencyVersion))
                {
                    throw FurionPluginDependencyException.VersionMismatch(manifest.Id, dependency.ToString(), dependency.ConstraintDescription, dependencyManifest.Version);
                }

                results.AddRange(await InstallCoreAsync(dependencyPackage, options, chain, rollbacks, cancellationToken));
            }

            foreach (var pluginId in plan.ToEnable)
            {
                if (!_records.TryGetValue(pluginId, out var pendingEnable))
                {
                    throw FurionPluginOperationException.DeveloperSourceNotManageable(pluginId);
                }

                var previousState = pendingEnable.State;
                var enabledRecords = await EnableCoreAsync(pluginId, cancellationToken);
                rollbacks.Add(async () =>
                {
                    var current = _records[pluginId];
                    await DeactivateEntryAsync(current, FurionDiscoveryRetireReason.Disabled, CancellationToken.None);
                    var reverted = current with { State = previousState, Failure = null };
                    lock (_sync)
                    {
                        _records[pluginId] = reverted;
                    }

                    await _store.SaveAsync(reverted, CancellationToken.None);
                });
                results.AddRange(enabledRecords);
            }

            await _reclamation.DrainAsync(manifest.Id, cancellationToken).ConfigureAwait(false);

            string? backupId = null;
            FurionPluginRecord? replacedRecord = null;
            byte[]? previousIntegrity = null;
            if (existingRecord is not null)
            {
                var newVersion = FurionSemanticVersion.Parse(manifest.Version);
                foreach (var dependentId in FurionPluginDependencyResolver.FindDependents(manifest.Id, DependencySnapshot()))
                {
                    var dependent = FindActive(dependentId);
                    if (dependent is null)
                    {
                        continue;
                    }

                    foreach (var dependency in dependent.Manifest.Dependencies)
                    {
                        if (dependency.Id != manifest.Id || dependency.IsSatisfiedBy(newVersion))
                        {
                            continue;
                        }

                        throw FurionPluginDependencyException.VersionMismatch(dependentId, dependency.ToString(), dependency.ConstraintDescription, manifest.Version);
                    }
                }

                if (newVersion < FurionSemanticVersion.Parse(existingRecord.Manifest.Version) && !options.AllowDowngrade)
                {
                    throw FurionPluginOperationException.DowngradeDenied(manifest.Id, existingRecord.Manifest.Version);
                }

                replacedRecord = existingRecord;
                var replaced = replacedRecord;
                var previousIntegrityPath = FurionPackageIntegrity.GetFilePath(_options, _environment, manifest.Id);
                previousIntegrity = File.Exists(previousIntegrityPath) ? await File.ReadAllBytesAsync(previousIntegrityPath, cancellationToken).ConfigureAwait(false) : null;
                rollbacks.Add(async () =>
                {
                    _storage.RestoreBackup(manifest.Id, backupId);
                    _ledger.RemoveRestart(manifest.Id, FurionDefaults.PendingRestartReasonUpgrade);
                    if (previousIntegrity is not null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(previousIntegrityPath)!);
                        await File.WriteAllBytesAsync(previousIntegrityPath, previousIntegrity, CancellationToken.None).ConfigureAwait(false);
                    }

                    lock (_sync)
                    {
                        _records[manifest.Id] = replaced;
                    }

                    await _store.SaveAsync(replaced, CancellationToken.None);
                    if (replaced.State is FurionPluginState.Enabled && _host.GetAssembly(manifest.Id) is null)
                    {
                        _ = await ActivateRecordAsync(replaced, CancellationToken.None);
                    }
                });
                _ledger.RegisterOperation(manifest.Id, "upgrade", manifest.Version);
                await UninstallCoreAsync(replaced, removeData: false, publishUninstalledEvent: false, eraseInstall: false, cancellationToken: cancellationToken).ConfigureAwait(false);
                backupId = _storage.Backup(manifest.Id);
                _ledger.RegisterOperation(manifest.Id, "upgrade", manifest.Version, backupId);
                _ = _reclamation.TryGetHandle(manifest.Id, out reclamationTail, out unloadedContext);
                if (unloadedContext is null)
                {
                    _ = _reclamation.TryGetContext(manifest.Id, out unloadedContext);
                }
            }

            rollbacks.Add(async () => await _storage.DeleteAsync(manifest.Id, CancellationToken.None));
            buffer.Position = 0;
            await _storage.StageAsync(manifest.Id, buffer, cancellationToken);
            var installPath = _storage.GetInstallPath(manifest.Id);
            var environment = _environment;
            buffer.Position = 0;
            await using (var integrityArchive = FurionPluginPackageReader.OpenArchive(buffer))
            {
                await FurionPackageIntegrity.WriteAsync(integrityArchive, manifest.Id, _options, environment, cancellationToken);
            }

            rollbacks.Add(() =>
            {
                FurionPackageIntegrity.Remove(_options, environment, manifest.Id);
                return Task.CompletedTask;
            });
            var entry = FurionPluginPackageLayout.ResolveEntry(manifest, installPath, manifest.Entry);

            var record = new FurionPluginRecord
            {
                PluginId = manifest.Id,
                Manifest = manifest,
                State = options.ActivateAfterInstall ? FurionPluginState.Enabled : existingRecord is { State: FurionPluginState.Disabled } ? FurionPluginState.Disabled : FurionPluginState.Installed,
                InstallPath = installPath,
                InstalledAtUtc = _timeProvider.GetUtcNow(),
                Entry = entry,
                Failure = null,
                Signature = manifest.Signature,
                TrustStatus = trustStatus
            };
            rollbacks.Add(async () =>
            {
                if (_records.TryGetValue(manifest.Id, out var current))
                {
                    await DeactivateEntryAsync(current, FurionDiscoveryRetireReason.Uninstalled, CancellationToken.None);
                }

                lock (_sync)
                {
                    _records.Remove(manifest.Id);
                }

                await _store.DeleteAsync(manifest.Id, CancellationToken.None);
                await _storage.DeleteAsync(manifest.Id, CancellationToken.None);
                _ledger.RemoveRestart(manifest.Id, FurionDefaults.PendingRestartReasonUpgrade);
                _ledger.RemoveCleanup(manifest.Id);
            });
            lock (_sync)
            {
                _records[manifest.Id] = record;
            }

            RefreshMountCaches();
            await _store.SaveAsync(record, cancellationToken);
            _ledger.RemoveCleanup(manifest.Id);
            if (existingRecord is null)
            {
                await _eventBus.PublishAsync(new FurionPluginInstalledEvent(manifest.Id, manifest.Version), CancellationToken.None);
                _residueDiagnoser?.Clear(manifest.Id);
            }

            var upgradeDeferred = false;
            if (options.ActivateAfterInstall)
            {
                if (existingRecord is not null && replacedRecord is not null)
                {
                    upgradeDeferred = await TryDeferUpgradeIfReplacedCopyNotReclaimedAsync(
                        manifest,
                        replacedRecord,
                        options.AllowUnsigned,
                        reclamationTail,
                        unloadedContext,
                        previousIntegrity,
                        backupId,
                        cancellationToken).ConfigureAwait(false);
                }

                if (!upgradeDeferred)
                {
                    record = await ActivateRecordAsync(record, cancellationToken, verifyIntegrity: false);
                    if (existingRecord is not null && record.State is FurionPluginState.Failed)
                    {
                        throw FurionPluginOperationException.ActivationFailed(manifest.Id, FurionDefaults.WatchdogStartupPhase, entry ?? "entry assembly", new InvalidOperationException(record.Failure ?? "Activation ended in the quarantined failed state without a recorded reason."));
                    }
                }
            }

            if (existingRecord is not null && !upgradeDeferred)
            {
                await _eventBus.PublishAsync(new FurionPluginUpgradedEvent(manifest.Id, existingRecord.Manifest.Version, manifest.Version), CancellationToken.None);
                _residueDiagnoser?.Clear(manifest.Id);
            }

            switch (upgradeDeferred)
            {
                case false when _storage.PendingUpgradeExists(manifest.Id):
                    _storage.DiscardPendingUpgrade(manifest.Id);
                    break;
                case true when replacedRecord is not null:
                    record = replacedRecord;
                    break;
            }

            _ledger.RemoveOperation(manifest.Id);
            if (backupId is not null && !upgradeDeferred)
            {
                committedBackupId = backupId;
            }

            results.Add(record);
        }
        catch (Exception ex)
        {
            installError = ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
            chain.RemoveAt(chain.Count - 1);
        }

        if (installError is not null)
        {
            if (existingRecord is not null)
            {
                await FurionPluginUnloadCollection.CollectForFileReleaseAsync(CancellationToken.None).ConfigureAwait(false);
            }

            await FurionPluginInstallationSupport.ExecuteRollbacksAsync(rollbacks, _logger);
            _ledger.RemoveOperation(manifest.Id);
            RefreshMountCaches();
            installError.Throw();
        }

        if (committedBackupId is not null)
        {
            CommitBackupCleanup(manifest.Id, committedBackupId);
        }

        FurionMetrics.PluginInstalled.Add(results.Count);
        return results;
    }

    /// <summary>
    /// 暂存升级前的信任判定
    /// </summary>
    /// <param name="manifest">升级包清单</param>
    /// <param name="allowUnsigned">本次升级是否已一次性放行未签名包</param>
    /// <exception cref="FurionPluginOperationException">严格信任档下暂存副本不受信且未放行未签名时抛出</exception>
    private void EvaluateStagedUpgradeTrustOrThrow(FurionPluginManifest manifest, bool allowUnsigned)
    {
        var stagedTrust = _trust.EvaluateStagedUpgrade(manifest);
        if (_options.PluginHost.PackageTrustPolicy is FurionPackageTrustPolicy.Strict
            && stagedTrust is not FurionPackageTrustStatus.Trusted
            && !allowUnsigned)
        {
            _logger.LogError(
                "Upgrade of plugin {PluginId} cannot be staged because the staged copy is not trusted under the strict package trust policy; the install fails now instead of being dropped at the next restart.",
                manifest.Id);
            throw manifest.Signature is { } stagedSignature
                ? FurionPluginOperationException.TrustUntrusted(manifest.Id, stagedSignature.Fingerprint, stagedSignature.Signer)
                : FurionPluginOperationException.TrustUnsigned(manifest.Id);
        }
    }

    /// <summary>
    /// 旧副本未回收时暂存升级副本
    /// </summary>
    /// <remarks>
    /// 升级不中止、不回滚，旧版继续运行，重启后应用新副本。
    /// 同版本重装不切换版本，旧副本晚一步回收也不转为待重启。
    /// 未签名放行标记随待重启条目保存，应用后清除。
    /// </remarks>
    /// <param name="manifest">新副本清单</param>
    /// <param name="replaced">被替换的旧副本记录</param>
    /// <param name="allowUnsigned">本次升级是否由管理员一次性放行未签名包</param>
    /// <param name="reclamationTail">旧副本回收尾任务，空表示无回收任务</param>
    /// <param name="unloadedContext">旧副本装载上下文弱引用</param>
    /// <param name="previousIntegrity">旧副本完整性表，空表示无旧表</param>
    /// <param name="backupId">旧副本备份标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已暂存待重启返回真，可原地升级返回假</returns>
    /// <exception cref="FurionPluginOperationException">严格信任档下暂存副本不受信且未放行未签名时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task<bool> TryDeferUpgradeIfReplacedCopyNotReclaimedAsync(
        FurionPluginManifest manifest,
        FurionPluginRecord replaced,
        bool allowUnsigned,
        Task? reclamationTail,
        WeakReference<AssemblyLoadContext>? unloadedContext,
        byte[]? previousIntegrity,
        string? backupId,
        CancellationToken cancellationToken)
    {
        if (string.Equals(manifest.Version, replaced.Manifest.Version, StringComparison.Ordinal))
        {
            return false;
        }
        if (reclamationTail is not null)
        {
            await using var pause = await _gate.PauseAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await reclamationTail.WaitAsync(s_replacedCopyReclaimWait, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
            }
        }

        if (!FurionPluginLoadContextProbe.IsAlive(unloadedContext))
        {
            return false;
        }

        if (_host is FurionPluginRuntimeHost selfReleasingHost && selfReleasingHost.HasPendingDeferredSelfRelease(manifest.Id))
        {
            _logger.LogInformation(
                "Plugin {PluginId} upgraded itself; the previous copy is released by the framework after the initiating request finishes, so the upgrade continues in place.",
                manifest.Id);
            return false;
        }

        var unsignedOverride = allowUnsigned && manifest.Signature is null;
        EvaluateStagedUpgradeTrustOrThrow(manifest, unsignedOverride);
        var probeDeadline = _timeProvider.GetTimestamp() + (long)(Stopwatch.Frequency * 1.2);
        while (_timeProvider.GetTimestamp() < probeDeadline)
        {
            var collected = await FurionPluginUnloadCollection.CollectForFileReleaseAsync(cancellationToken).ConfigureAwait(false);
            if (!collected)
            {
                break;
            }

            if (!FurionPluginLoadContextProbe.IsAlive(unloadedContext))
            {
                return false;
            }

            await Task.Delay(s_replacedCopyReclaimPollInterval, cancellationToken).ConfigureAwait(false);
        }

        var pluginId = manifest.Id;
        if (unsignedOverride)
        {
            _logger.LogInformation(
                "Plugin {PluginId} staged upgrade is unsigned and an authenticated administrator explicitly allowed it for this upgrade; the staged copy is applied on the next host restart.",
                pluginId);
        }

        _storage.HoldInstalledForPendingUpgrade(pluginId);
        await FurionPackageIntegrity.CopyCurrentToStagedAsync(_options, _environment, pluginId, CancellationToken.None).ConfigureAwait(false);

        var integrityPath = FurionPackageIntegrity.GetFilePath(_options, _environment, pluginId);
        if (previousIntegrity is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(integrityPath)!);
            await File.WriteAllBytesAsync(integrityPath, previousIntegrity, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            FurionPackageIntegrity.Remove(_options, _environment, pluginId);
        }

        _storage.RestoreBackup(pluginId, backupId);

        lock (_sync)
        {
            _records[pluginId] = replaced;
        }

        await _store.SaveAsync(replaced, CancellationToken.None).ConfigureAwait(false);

        var restored = await ActivateRecordAsync(replaced, CancellationToken.None).ConfigureAwait(false);
        if (restored.State is FurionPluginState.Failed)
        {
            _logger.LogWarning("Plugin {PluginId} was restored to its previous version after the upgrade could not complete in place; the new version is staged for a host restart.", pluginId);
        }

        _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUnload);
        _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonDisable);
        _ledger.RegisterRestart(pluginId, manifest.Version, FurionDefaults.PendingRestartReasonUpgrade, unsignedOverride);
        _logger.LogWarning("Plugin {PluginId} upgrade is staged for a host restart; the previous version keeps running until then.", pluginId);
        return true;
    }

    /// <summary>
    /// 提交升级备份清理
    /// </summary>
    /// <remarks>
    /// 删除失败由清扫重试。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="backupId">备份标识</param>
    private void CommitBackupCleanup(string pluginId, string backupId)
    {
        try
        {
            _storage.MarkBackupCommitted(backupId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to write the cleanup marker for backup {BackupId} of plugin {PluginId}; the residue sweep will still retry the cleanup.", backupId, pluginId);
        }

        if (_storage.TryPurgeBackup(backupId))
        {
            _residueDiagnoser?.Clear(pluginId);
        }
        else
        {
            _residueDiagnoser?.RecordStaleBackup(pluginId);
        }
    }
}

