// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Development;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心，插件生命周期操作的总入口
/// </summary>
/// <remarks>
/// 写操作串行执行。
/// 插件记录在宿主重启后恢复。
/// 卸载不等待回收。
/// </remarks>
internal sealed partial class FurionPluginRegistry : IFurionPluginRegistry, IFurionPluginRegistryLifecycle,
    IFurionPluginActivationContext, IFurionDeveloperPluginRegistryView
{
    /// <summary>
    /// 插件记录存储
    /// </summary>
    private readonly IFurionPluginStore _store;

    /// <summary>
    /// 插件文件存储
    /// </summary>
    private readonly IFurionPluginStorage _storage;

    /// <summary>
    /// 插件装载宿主
    /// </summary>
    private readonly IFurionPluginHost _host;

    /// <summary>
    /// 事件总线
    /// </summary>
    private readonly FurionEventBus _eventBus;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 外部进程宿主，未启用进程插件子系统时为空
    /// </summary>
    private readonly FurionExternalProcessHost? _externalProcessHost;

    /// <summary>
    /// 插件目录服务，缺失时无法自动安装依赖
    /// </summary>
    private readonly IFurionPluginCatalog? _catalog;

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 待重启/待清理清单
    /// </summary>
    private readonly FurionPendingLedger _ledger;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginRegistry> _logger;

    /// <summary>
    /// 包签名与作者信任判定
    /// </summary>
    private readonly FurionPackageTrustEvaluator _trust;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 卸载回收器
    /// </summary>
    private readonly FurionPluginReclaimer _reclaimer;

    /// <summary>
    /// 卸载后的回收协调
    /// </summary>
    private readonly FurionPluginReclamationCoordinator _reclamation;

    /// <summary>
    /// 待重启升级副本应用器
    /// </summary>
    private readonly FurionPluginPendingUpgradeApplier _pendingUpgrades;

    /// <summary>
    /// 启动时发现的被中断操作插件标识
    /// </summary>
    /// <remarks>
    /// 这些插件的旧版本备份不参与残留删除。
    /// </remarks>
    private HashSet<string> _recoveryOperationPluginIds = [];

    /// <summary>
    /// 插件激活与失败隔离
    /// </summary>
    private readonly FurionPluginActivationService _activation;

    /// <summary>
    /// 开发模式插件激活器
    /// </summary>
    private readonly FurionDeveloperPluginActivator _developerActivator;

    /// <summary>
    /// 卸载残留诊断器，未装配时为空
    /// </summary>
    private readonly FurionPluginResidueDiagnoser? _residueDiagnoser;

    /// <summary>
    /// 开发模式插件记录
    /// </summary>
    private readonly List<FurionPluginRecord> _developerPlugins = [];

    /// <summary>
    /// 变更门控
    /// </summary>
    private readonly FurionPluginGateCoordinator _gate;

    /// <summary>
    /// 意外退出收尾等待变更锁的上限，60 秒
    /// </summary>
    /// <remarks>
    /// 超时放弃本次收尾并记日志。
    /// </remarks>
    private static readonly TimeSpan s_unexpectedExitGateWaitTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 升级与重载等待旧副本回收的上限，2 秒
    /// </summary>
    private static readonly TimeSpan s_replacedCopyReclaimWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 旧副本回收探测的间隔，250 毫秒
    /// </summary>
    private static readonly TimeSpan s_replacedCopyReclaimPollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// 记录与挂载缓存同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 已安装插件记录字典
    /// </summary>
    private readonly Dictionary<string, FurionPluginRecord> _records = new(StringComparer.Ordinal);

    /// <summary>
    /// 是否已装载持久化记录
    /// </summary>
    private bool _loaded;

    /// <summary>
    /// 活跃根前端插件标识缓存
    /// </summary>
    private string? _activeRootMountPluginId;

    /// <summary>
    /// 活跃管理控制台插件标识缓存
    /// </summary>
    private string? _activeAdminMountPluginId;

    /// <summary>
    /// 初始化插件注册中心
    /// </summary>
    /// <param name="core">核心依赖</param>
    /// <param name="integrations">可选集成</param>
    /// <exception cref="ArgumentNullException">核心依赖、可选集成或包签名算法为空时抛出</exception>
    public FurionPluginRegistry(FurionPluginRegistryCore core, FurionPluginRegistryIntegrations integrations)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(integrations);
        ArgumentNullException.ThrowIfNull(integrations.PackageSignature);
        var effectiveTimeProvider = core.TimeProvider ?? TimeProvider.System;
        (_store, _storage, _host, _eventBus, _environment, _options, _ledger, _logger, _externalProcessHost, _catalog,
            _timeProvider) = (core.Store, core.Storage, core.Host, core.EventBus, core.Environment, core.Options,
            core.Ledger, core.Logger, integrations.ExternalProcessHost, integrations.Catalog, effectiveTimeProvider);
        _gate = new FurionPluginGateCoordinator(core.Logger, integrations.Services?.GetService<IHttpContextAccessor>());
        _host.SetChangeGatePause(cancellationToken => _gate.PauseAsync(cancellationToken));
        _reclaimer = core.Reclaimer ?? new FurionPluginReclaimer(core.Storage, core.Environment, core.Options,
            effectiveTimeProvider, logger: null);
        _residueDiagnoser = integrations.ResidueDiagnoser;
        _trust = new FurionPackageTrustEvaluator(core.Options, core.Environment, integrations.TrustStore,
            integrations.PackageSignature, core.EventBus, effectiveTimeProvider, core.Logger);
        _reclamation = new FurionPluginReclamationCoordinator(
            core.Storage,
            _reclaimer,
            integrations.ResidueDiagnoser,
            core.Ledger,
            core.Options,
            core.Environment,
            core.Logger,
            Find,
            RunExclusiveAsync,
            () => _gate.IsHeld,
            pluginId => _host is FurionPluginRuntimeHost selfReleasingHost
                ? selfReleasingHost.GetPendingDeferredSelfRelease(pluginId)
                : null);
        _pendingUpgrades = new FurionPluginPendingUpgradeApplier(
            core.Storage,
            core.Options,
            core.Environment,
            core.Ledger,
            core.Logger,
            Find,
            (pluginId, record) =>
            {
                lock (_sync)
                {
                    _records[pluginId] = record;
                }
            },
            record => _store.SaveAsync(record, CancellationToken.None),
            CommitBackupCleanup,
            integrations.Services,
            RefreshMountCaches);
        _activation = new FurionPluginActivationService(this, core.EventBus, core.Logger);
        _developerActivator = new FurionDeveloperPluginActivator(core.Options, core.Environment, core.Host,
            effectiveTimeProvider, core.Logger, this, _externalProcessHost);
        ClearResolvedRestartsAtStartup();
    }

    /// <summary>
    /// 清空本次启动已解决的待重启条目
    /// </summary>
    /// <remarks>
    /// 升级待重启条目保留。
    /// </remarks>
    private void ClearResolvedRestartsAtStartup()
    {
        foreach (var restart in _ledger.GetRestarts())
        {
            if (restart.Reason is FurionDefaults.PendingRestartReasonUnload
                or FurionDefaults.PendingRestartReasonDisable)
            {
                _ledger.RemoveRestart(restart.PluginId, restart.Reason);
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package,
        FurionInstallOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        options ??= new FurionInstallOptions();
        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            using var buffer = await FurionPluginInstallationSupport.CopyPackageAsync(package,
                _options.PluginHost.MaxPackageSizeBytes, cancellationToken);
            CheckPackageSize(buffer.Length);
            await using var zip = FurionPluginPackageReader.OpenArchive(buffer);
            var manifest = FurionPluginPackageReader.ReadManifest(zip);
            if (IsCoveredByDeveloperSource(manifest.Id))
            {
                throw FurionPluginOperationException.DeveloperSourceNotManageable(manifest.Id);
            }

            var existing = Find(manifest.Id);
            if (existing is not null && !options.ReplaceExisting)
            {
                throw new FurionPluginAlreadyInstalledException(manifest.Id, existing.Manifest.Version);
            }

            buffer.Position = 0;
            var rollbacks = new List<Func<Task>>();
            return await InstallCoreAsync(buffer, options, null, rollbacks, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionPluginRecord>> UpgradeAsync(Stream package,
        FurionInstallOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);

        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            using var buffer = await FurionPluginInstallationSupport.CopyPackageAsync(package,
                _options.PluginHost.MaxPackageSizeBytes, cancellationToken);
            CheckPackageSize(buffer.Length);
            await using var zip = FurionPluginPackageReader.OpenArchive(buffer);
            var manifest = FurionPluginPackageReader.ReadManifest(zip);
            if (IsCoveredByDeveloperSource(manifest.Id))
            {
                throw FurionPluginOperationException.DeveloperSourceNotManageable(manifest.Id);
            }

            var existingRecord = Find(manifest.Id) ?? throw new FurionPluginNotFoundException(manifest.Id);

            var upgradeOptions = (options ?? new FurionInstallOptions()) with
            {
                ReplaceExisting = true,
                ActivateAfterInstall = existingRecord.State == FurionPluginState.Enabled
            };

            buffer.Position = 0;
            var rollbacks = new List<Func<Task>>();
            return await InstallCoreAsync(buffer, upgradeOptions, null, rollbacks, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 安装随宿主分发插件包，开发来源覆盖时跳过
    /// </summary>
    /// <param name="package">插件包流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已安装返回真，被开发来源覆盖返回假</returns>
    /// <exception cref="ArgumentNullException">插件包流为空时抛出</exception>
    /// <exception cref="FurionPluginAlreadyInstalledException">同标识已安装时抛出</exception>
    internal async Task<bool> TryInstallBundledAsync(Stream package, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            using var buffer = await FurionPluginInstallationSupport.CopyPackageAsync(package,
                _options.PluginHost.MaxPackageSizeBytes, cancellationToken);
            CheckPackageSize(buffer.Length);
            await using var zip = FurionPluginPackageReader.OpenArchive(buffer);
            var manifest = FurionPluginPackageReader.ReadManifest(zip);
            if (IsCoveredByDeveloperSource(manifest.Id))
            {
                _logger.LogInformation(
                    "Bundled plugin {PluginId} is covered by a developer plugin source; install skipped.", manifest.Id);
                return false;
            }

            var existing = Find(manifest.Id);
            if (existing is not null)
            {
                throw new FurionPluginAlreadyInstalledException(manifest.Id, existing.Manifest.Version);
            }

            buffer.Position = 0;
            var rollbacks = new List<Func<Task>>();
            await InstallCoreAsync(buffer,
                new FurionInstallOptions
                {
                    ReplaceExisting = false,
                    ChannelTrusted = true,
                    ActivateAfterInstall = true
                }, null, rollbacks, cancellationToken);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 取可管理的插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    /// <exception cref="FurionPluginOperationException">插件由开发来源直载、运行时不可装卸时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件既未安装也无开发来源时抛出</exception>
    private FurionPluginRecord RequireManagedRecord(string pluginId)
    {
        lock (_sync)
        {
            if (_records.TryGetValue(pluginId, out var record))
            {
                return record;
            }

            if (_developerPlugins.Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)))
            {
                throw FurionPluginOperationException.DeveloperSourceNotManageable(pluginId);
            }
        }

        throw new FurionPluginNotFoundException(pluginId);
    }

    /// <summary>
    /// 判定插件标识是否已被开发来源覆盖
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被开发来源覆盖返回真</returns>
    private bool IsCoveredByDeveloperSource(string pluginId)
    {
        lock (_sync)
        {
            return _developerPlugins.Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 停用失败时仍继续完成卸载，完成后把停用异常抛给调用方。
    /// 调用方拿到异常时插件已从注册中心移除，重试按插件不存在处理。
    /// </remarks>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public async Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId,
        FurionUninstallOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (pluginId == FurionDefaults.BrainId)
        {
            throw FurionPluginOperationException.BrainNotRemovable();
        }

        options ??= new FurionUninstallOptions();
        return await RunExclusiveAsync(async () =>
        {
            await EnsureLoadedAsync(cancellationToken);
            var target = RequireManagedRecord(pluginId);
            if (target.Manifest.IsSystem && !options.AllowSystem)
            {
                throw FurionPluginOperationException.SystemProtected(pluginId);
            }

            var plan = FurionPluginDependencyResolver.PlanUninstall(pluginId, DependencySnapshot(), options.Cascade);
            foreach (var id in plan.Order)
            {
                if (!_records.TryGetValue(id, out var record))
                {
                    throw FurionPluginOperationException.DeveloperSourceNotManageable(id);
                }

                if (record.Manifest.IsSystem && !options.AllowSystem)
                {
                    throw FurionPluginOperationException.SystemProtected(id);
                }
            }

            var chain = new List<FurionPluginRecord>();
            foreach (var id in plan.Order)
            {
                chain.AddRange(await UninstallCoreAsync(_records[id], options.RemoveData,
                    cancellationToken: cancellationToken));
            }

            return (IReadOnlyList<FurionPluginRecord>)chain;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 在变更锁内独占执行
    /// </summary>
    /// <typeparam name="T">返回类型</typeparam>
    /// <param name="operation">受锁保护的异步操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作结果</returns>
    private Task<T> RunExclusiveAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
        => _gate.RunExclusiveAsync(operation, cancellationToken);

    /// <summary>
    /// 装载持久化记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return;
        }

        var records = await _store.LoadAsync(cancellationToken);
        lock (_sync)
        {
            foreach (var record in records)
            {
                _records[record.PluginId] = string.IsNullOrEmpty(record.InstallPath)
                    ? record with { InstallPath = _storage.GetInstallPath(record.PluginId) }
                    : record;
            }
        }

        var operations = _ledger.GetOperations();
        await ReconcileInterruptedUpgradesAsync(operations, cancellationToken).ConfigureAwait(false);
        await RestoreOperationsWithoutRecordsAsync(operations, cancellationToken).ConfigureAwait(false);
        if (operations.Count > 0)
        {
            foreach (var operation in operations)
            {
                _logger.LogWarning(
                    "Found an interrupted {Operation} of plugin {PluginId} to version {TargetVersion} (backup {BackupId}); its backup is preserved for recovery.",
                    operation.Operation,
                    operation.PluginId,
                    operation.TargetVersion,
                    operation.BackupId ?? "n/a");
            }

            lock (_sync)
            {
                _recoveryOperationPluginIds = [.. operations.Select(static operation => operation.PluginId)];
            }

            _ledger.ClearOperations();
        }

        RefreshMountCaches();
        lock (_sync)
        {
            _loaded = true;
        }
    }

    /// <summary>
    /// 对账中断升级的安装目录与记录
    /// </summary>
    /// <remarks>
    /// 安装目录版本与记录不同且校验通过时按目录清单更新记录。
    /// 校验失败且有备份时恢复备份。
    /// </remarks>
    /// <param name="operations">中断的安装操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ReconcileInterruptedUpgradesAsync(
        IReadOnlyList<(string PluginId, string Operation, string TargetVersion, string? BackupId)> operations,
        CancellationToken cancellationToken)
    {
        KeyValuePair<string, FurionPluginRecord>[] snapshot;
        lock (_sync)
        {
            snapshot = _records.ToArray();
        }

        foreach (var (pluginId, record) in snapshot)
        {
            var manifestPath = Path.Combine(record.InstallPath, FurionDefaults.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                var interruptedUpgrade = operations.FirstOrDefault(operation =>
                    string.Equals(operation.PluginId, pluginId, StringComparison.Ordinal)
                    && string.Equals(operation.Operation, "upgrade", StringComparison.Ordinal));
                if (interruptedUpgrade.PluginId is not null && interruptedUpgrade.BackupId is null)
                {
                    if (_storage.TryRestoreLatestBackup(pluginId, record.Manifest.Version))
                    {
                        _ledger.RegisterRestart(pluginId, record.Manifest.Version, FurionDefaults.PendingRestartReasonUpgrade);
                        _logger.LogWarning(
                            "Restored the previous copy of plugin {PluginId} because its install directory was missing after an interrupted upgrade; a pending restart entry is kept.",
                            pluginId);
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Could not restore a usable backup of plugin {PluginId} after an interrupted upgrade; the record is left unchanged for the next startup.",
                            pluginId);
                    }
                }

                continue;
            }

            FurionPluginManifest installed;
            try
            {
                installed = FurionPluginManifestParser.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FurionSerializationException)
            {
                _logger.LogWarning(exception, "The installed manifest of plugin {PluginId} could not be read while reconciling an interrupted upgrade; the record is left unchanged.", pluginId);
                continue;
            }

            if (string.Equals(installed.Version, record.Manifest.Version, StringComparison.Ordinal))
            {
                continue;
            }

            var table = FurionPackageIntegrity.Load(_options, _environment, pluginId);
            var verified = table is not null && FurionPackageIntegrity.Verify(record.InstallPath, installed.Entry, table, out _);
            if (verified)
            {
                var reconciled = record with
                {
                    Manifest = installed,
                    Entry = installed.Entry,
                    InstallPath = record.InstallPath
                };
                await _store.SaveAsync(reconciled, cancellationToken).ConfigureAwait(false);
                lock (_sync)
                {
                    _records[pluginId] = reconciled;
                }

                _ledger.RegisterRestart(pluginId, installed.Version, FurionDefaults.PendingRestartReasonUpgrade);
                _logger.LogWarning(
                    "Reconciled plugin {PluginId} to installed version {Version} after an interrupted upgrade; a pending restart entry is kept.",
                    pluginId,
                    installed.Version);
                continue;
            }

            var backupId = operations.FirstOrDefault(operation =>
                string.Equals(operation.PluginId, pluginId, StringComparison.Ordinal) &&
                string.Equals(operation.Operation, "upgrade", StringComparison.Ordinal)).BackupId;
            if (backupId is not null)
            {
                _storage.RestoreBackup(pluginId, backupId);
                _logger.LogWarning(
                    "Restored the previous copy of plugin {PluginId} because the installed version {Version} failed integrity verification after an interrupted upgrade.",
                    pluginId,
                    installed.Version);
                continue;
            }

            _logger.LogWarning(
                "Plugin {PluginId} has installed version {Version} but record version {RecordVersion}, and its integrity could not be verified; manual inspection is required.",
                pluginId,
                installed.Version,
                record.Manifest.Version);
        }
    }

    /// <summary>
    /// 用升级备份恢复已丢失记录的插件
    /// </summary>
    /// <remarks>
    /// 记录删除后崩溃时，仅凭备份和升级操作登记恢复旧版本。
    /// 恢复后登记升级待重启，安装目录与记录都回到旧版本。
    /// </remarks>
    /// <param name="operations">中断的安装操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RestoreOperationsWithoutRecordsAsync(
        IReadOnlyList<(string PluginId, string Operation, string TargetVersion, string? BackupId)> operations,
        CancellationToken cancellationToken)
    {
        foreach (var operation in operations)
        {
            if (operation.BackupId is null
                || !string.Equals(operation.Operation, "upgrade", StringComparison.Ordinal))
            {
                continue;
            }

            lock (_sync)
            {
                if (_records.ContainsKey(operation.PluginId))
                {
                    continue;
                }
            }

            try
            {
                _storage.RestoreBackup(operation.PluginId, operation.BackupId);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(exception, "Restoring the previous copy of plugin {PluginId} from backup {BackupId} failed; the backup is kept for manual recovery.", operation.PluginId, operation.BackupId);
                continue;
            }

            var installPath = _storage.GetInstallPath(operation.PluginId);
            var manifestPath = Path.Combine(installPath, FurionDefaults.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                _logger.LogWarning("The restored copy of plugin {PluginId} has no manifest; manual inspection is required.", operation.PluginId);
                continue;
            }

            FurionPluginManifest manifest;
            try
            {
                manifest = FurionPluginManifestParser.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FurionSerializationException)
            {
                _logger.LogWarning(exception, "The restored manifest of plugin {PluginId} could not be read; manual inspection is required.", operation.PluginId);
                continue;
            }

            var recovered = new FurionPluginRecord
            {
                PluginId = operation.PluginId,
                Manifest = manifest,
                State = FurionPluginState.Enabled,
                InstallPath = installPath,
                InstalledAtUtc = _timeProvider.GetUtcNow(),
                Entry = manifest.Entry
            };
            await _store.SaveAsync(recovered, cancellationToken).ConfigureAwait(false);
            lock (_sync)
            {
                _records[operation.PluginId] = recovered;
            }

            _ledger.RegisterRestart(operation.PluginId, manifest.Version, FurionDefaults.PendingRestartReasonUpgrade);
            _logger.LogWarning(
                "Restored plugin {PluginId} to version {Version} from the previous copy after an interrupted upgrade deleted its record; the upgrade is staged for a host restart.",
                operation.PluginId,
                manifest.Version);
        }
    }

    /// <summary>
    /// 解析根前端槽位占位者
    /// </summary>
    /// <remarks>
    /// 只把已启用的记录算作占位。
    /// </remarks>
    /// <param name="exceptPluginId">豁免插件标识</param>
    /// <returns>占位者插件标识，无占位时为空</returns>
    private string? ResolveRootMountOccupier(string? exceptPluginId)
    {
        lock (_sync)
        {
            return !string.Equals(_activeRootMountPluginId, exceptPluginId, StringComparison.Ordinal)
                ? _activeRootMountPluginId
                : null;
        }
    }

    /// <summary>
    /// 解析管理控制台槽位占位者
    /// </summary>
    /// <param name="exceptPluginId">豁免插件标识，通常是正在安装或启用的插件</param>
    /// <returns>占位者插件标识，无占位时为空</returns>
    private string? ResolveAdminMountOccupier(string? exceptPluginId)
    {
        lock (_sync)
        {
            return !string.Equals(_activeAdminMountPluginId, exceptPluginId, StringComparison.Ordinal)
                ? _activeAdminMountPluginId
                : null;
        }
    }

    /// <summary>
    /// 重算两个前端槽的活跃插件缓存
    /// </summary>
    private void RefreshMountCaches()
    {
        lock (_sync)
        {
            _activeRootMountPluginId = null;
            _activeAdminMountPluginId = null;
            foreach (var record in _records.Values.Concat(_developerPlugins))
            {
                if (record.State is not FurionPluginState.Enabled)
                {
                    continue;
                }

                switch (record.Manifest.MountAt)
                {
                    case FurionPluginMountSlot.Root:
                        _activeRootMountPluginId ??= record.PluginId;
                        break;
                    case FurionPluginMountSlot.Admin:
                        _activeAdminMountPluginId ??= record.PluginId;
                        break;
                }
            }
        }
    }

    /// <summary>
    /// 等待后台回收结束并写回清理台账
    /// </summary>
    /// <param name="pluginId">插件标识，空表示全部</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal async Task DrainReclamationsAsync(string? pluginId, CancellationToken cancellationToken)
    {
        await _reclamation.DrainAsync(pluginId, cancellationToken).ConfigureAwait(false);
        _ledger.FlushPendingCleanupRemovals();
    }

    /// <summary>
    /// 为待回收插件构造装载上下文弱引用
    /// </summary>
    /// <param name="assembly">插件入口程序集，空表示未加载</param>
    /// <returns>装载上下文弱引用，缺失或不可回收时为空</returns>
    internal static WeakReference<AssemblyLoadContext>? CreateContextReference(Assembly? assembly)
    {
        var context = assembly is null ? null : AssemblyLoadContext.GetLoadContext(assembly);
        return context is { IsCollectible: true } ? new WeakReference<AssemblyLoadContext>(context) : null;
    }

    /// <summary>
    /// 读取已登记未回收的装载上下文弱引用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contextReference">装载上下文弱引用</param>
    /// <returns>登记过上下文返回真</returns>
    internal bool TryGetTrackedLoadContext(string pluginId, out WeakReference<AssemblyLoadContext>? contextReference) =>
        _reclamation.TryGetContext(pluginId, out contextReference);

    /// <summary>
    /// 卸载插件
    /// </summary>
    /// <remarks>
    /// 卸载后重新安装会取消已登记的清理。
    /// 安装目录或记录删除失败时由周期清扫重试。
    /// </remarks>
    /// <param name="record">待卸载插件记录</param>
    /// <param name="removeData">是否抹除数据文件</param>
    /// <param name="publishUninstalledEvent">是否发布卸载事件与计数，默认真，升级替换时传假</param>
    /// <param name="eraseInstall">为真时删除安装目录与辅助文件，默认真</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>被卸载的插件记录</returns>
    private async Task<IReadOnlyList<FurionPluginRecord>> UninstallCoreAsync(FurionPluginRecord record, bool removeData,
        bool publishUninstalledEvent = true, bool eraseInstall = true, CancellationToken cancellationToken = default)
    {
        var uninstalledAssembly = _host.GetAssembly(record.PluginId);
        var contextReference = CreateContextReference(uninstalledAssembly);
        if (contextReference is null && _reclamation.TryGetContext(record.PluginId, out var trackedContext))
        {
            contextReference = trackedContext;
        }

        ExceptionDispatchInfo? deactivationError = null;
        try
        {
            await DeactivateEntryAsync(record, FurionDiscoveryRetireReason.Uninstalled, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            deactivationError = ExceptionDispatchInfo.Capture(ex);
            if (contextReference is not null)
            {
                _ledger.RegisterRestart(record.PluginId, record.Manifest.Version, FurionDefaults.PendingRestartReasonUnload);
            }
        }

        var deactivationDeferred = _ledger.GetRestarts().Any(entry =>
            string.Equals(entry.PluginId, record.PluginId, StringComparison.Ordinal)
            && string.Equals(entry.Reason, FurionDefaults.PendingRestartReasonUnload, StringComparison.Ordinal));
        var storeDeleted = false;
        var auxiliaryCleaned = false;
        try
        {
            if (eraseInstall)
            {
                _ledger.RegisterCleanup(record.PluginId, removeData, removeRecord: true, clearRestarts: !deactivationDeferred);
            }

            FurionSharedContracts.Remove(record.PluginId);
            lock (_sync)
            {
                _records.Remove(record.PluginId);
            }

            try
            {
                await _store.DeleteAsync(record.PluginId, CancellationToken.None);
                storeDeleted = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to delete the persisted record of plugin {PluginId}; the periodic cleanup sweep retries it so the plugin cannot reappear after a restart.",
                    record.PluginId);
                _reclamation.RegisterCleanup(record.PluginId, removeData, removeRecord: true);
            }

            auxiliaryCleaned = !eraseInstall || _reclamation.RemoveAuxiliaryState(record.PluginId);
            if (!auxiliaryCleaned)
            {
                _reclamation.RegisterCleanup(record.PluginId, removeData);
            }
            else if (!eraseInstall && storeDeleted)
            {
                _ledger.RemoveCleanup(record.PluginId);
            }

            RefreshMountCaches();
            if (publishUninstalledEvent)
            {
                var uninstalledAssemblyName = uninstalledAssembly?.GetName();
                await _eventBus.PublishAsync(
                    new FurionPluginUninstalledEvent(record.PluginId, record.Manifest.Version, removeData,
                        uninstalledAssemblyName?.Name, uninstalledAssemblyName?.Version?.ToString()), CancellationToken.None);
                FurionMetrics.PluginUninstalled.Add(1);
            }
        }
        finally
        {
            uninstalledAssembly = null;
            FurionAbandonedCallbackRegistry.Remove(record.PluginId);
            if (!deactivationDeferred && !eraseInstall)
            {
                _ledger.RemoveRestarts(record.PluginId, FurionDefaults.PendingRestartReasonUnload,
                    FurionDefaults.PendingRestartReasonDisable, FurionDefaults.PendingRestartReasonUpgrade);
            }

            _ = _reclamation.Schedule(record.PluginId, record.Manifest.Version, contextReference, eraseInstall,
                removeData, FurionDefaults.PendingRestartReasonUnload, clearCleanupOnSuccess: eraseInstall && storeDeleted && auxiliaryCleaned);
        }

        deactivationError?.Throw();
        return [record];
    }

    /// <summary>
    /// 持久化插件记录
    /// </summary>
    /// <remarks>
    /// 失败只记日志并继续，取消异常照常抛出。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="store">插件记录存储</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static async Task PersistSafelyAsync(FurionPluginRecord record, IFurionPluginStore store, ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            await store.SaveAsync(record, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to persist plugin {PluginId} record; continuing in memory.", record.PluginId);
        }
    }

    /// <summary>
    /// 校验包大小
    /// </summary>
    /// <param name="size">包字节数</param>
    /// <exception cref="FurionPluginPackageException">超过大小上限时抛出</exception>
    private void CheckPackageSize(long size)
    {
        if (size > _options.PluginHost.MaxPackageSizeBytes)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"Package size {size} bytes exceeds the limit {_options.PluginHost.MaxPackageSizeBytes} bytes.");
        }
    }
}
