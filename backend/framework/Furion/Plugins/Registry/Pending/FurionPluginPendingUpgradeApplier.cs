// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 启动前应用待重启升级副本
/// </summary>
/// <remarks>
/// 待重启副本缺失或清单读不出来时保留旧版，不阻断其余插件启动。
/// </remarks>
internal sealed class FurionPluginPendingUpgradeApplier
{
    /// <summary>
    /// 插件文件存储
    /// </summary>
    private readonly IFurionPluginStorage _storage;

    /// <summary>
    /// 宿主选项
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 待重启与待清理台账
    /// </summary>
    private readonly FurionPendingLedger _ledger;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 按插件标识读取记录
    /// </summary>
    private readonly Func<string, FurionPluginRecord?> _find;

    /// <summary>
    /// 替换内存记录
    /// </summary>
    private readonly Action<string, FurionPluginRecord> _replace;

    /// <summary>
    /// 持久化记录
    /// </summary>
    private readonly Func<FurionPluginRecord, Task> _save;

    /// <summary>
    /// 丢弃升级备份
    /// </summary>
    private readonly Action<string, string> _discardBackup;

    /// <summary>
    /// 刷新注册中心挂载槽缓存
    /// </summary>
    private readonly Action? _refreshMountCaches;

    /// <summary>
    /// 受信作者指纹库
    /// </summary>
    private readonly IFurionPackageTrustStore? _trustStore;

    /// <summary>
    /// 初始化待重启升级应用器
    /// </summary>
    /// <param name="storage">插件文件存储</param>
    /// <param name="options">宿主选项</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="ledger">待重启与待清理台账</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="find">按插件标识读取记录</param>
    /// <param name="replace">替换内存记录</param>
    /// <param name="save">持久化记录</param>
    /// <param name="discardBackup">丢弃升级备份</param>
    /// <param name="services">宿主服务提供器，默认空</param>
    /// <param name="refreshMountCaches">刷新注册中心挂载槽缓存，默认空</param>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    public FurionPluginPendingUpgradeApplier(
        IFurionPluginStorage storage,
        FurionOptions options,
        IHostEnvironment environment,
        FurionPendingLedger ledger,
        ILogger logger,
        Func<string, FurionPluginRecord?> find,
        Action<string, FurionPluginRecord> replace,
        Func<FurionPluginRecord, Task> save,
        Action<string, string> discardBackup,
        IServiceProvider? services = null,
        Action? refreshMountCaches = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(replace);
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(discardBackup);
        _storage = storage;
        _options = options;
        _environment = environment;
        _ledger = ledger;
        _logger = logger;
        _find = find;
        _replace = replace;
        _save = save;
        _discardBackup = discardBackup;
        _refreshMountCaches = refreshMountCaches;
        _trustStore = services?.GetService(typeof(IFurionPackageTrustStore)) as IFurionPackageTrustStore;
    }

    /// <summary>
    /// 应用全部待重启升级副本
    /// </summary>
    /// <remarks>
    /// 仍处于禁用状态的插件保留副本与台账条目，等重新启用时再应用。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>待下次启动重试或重新启用的插件标识</returns>
    public async Task<IReadOnlyCollection<string>> ApplyAsync(CancellationToken cancellationToken)
    {
        var retained = new List<string>();
        var upgrades = _ledger.GetRestarts()
            .Where(restart => restart.Reason == FurionDefaults.PendingRestartReasonUpgrade)
            .Select(restart => restart.PluginId)
            .ToList();

        foreach (var pluginId in upgrades)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await TryApplyAsync(pluginId, applyWhenDisabled: false, cancellationToken).ConfigureAwait(false))
            {
                retained.Add(pluginId);
            }
        }

        return retained;
    }

    /// <summary>
    /// 应用指定插件的待重启升级副本
    /// </summary>
    /// <remarks>
    /// 重新启用插件时调用，禁用状态也应用。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已应用或无需应用返回真，其余返回假</returns>
    public Task<bool> ApplyForPluginAsync(string pluginId, CancellationToken cancellationToken)
        => TryApplyAsync(pluginId, applyWhenDisabled: true, cancellationToken);

    /// <summary>
    /// 尝试应用单个插件的待重启升级副本
    /// </summary>
    /// <remarks>
    /// 应用前重验作者签名，验签失败时保留旧版本并丢弃副本。
    /// 带放行标记的未签名副本按未签名应用。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="applyWhenDisabled">为真时禁用状态也应用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已应用或无需应用返回真，其余返回假</returns>
    private async Task<bool> TryApplyAsync(string pluginId, bool applyWhenDisabled, CancellationToken cancellationToken)
    {
        var previous = _find(pluginId);
        if (previous is null)
        {
            _logger.LogWarning(
                "The record of plugin {PluginId} is missing or unreadable; the staged upgrade and its pending-restart entry are kept for recovery instead of being discarded.",
                pluginId);
            return false;
        }

        if (!_storage.PendingUpgradeExists(pluginId))
        {
            FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
            return true;
        }

        if (!applyWhenDisabled && previous.State is FurionPluginState.Disabled)
        {
            return false;
        }

        var pendingPath = _storage.GetPendingUpgradePath(pluginId);
        var stagedTable = FurionPackageIntegrity.LoadStaged(_options, _environment, pluginId);
        if (stagedTable is null)
        {
            _logger.LogError(
                "The staged upgrade of plugin {PluginId} has no expected integrity table; the previous version is kept and the staged copy is discarded.",
                pluginId);
            _storage.DiscardPendingUpgrade(pluginId);
            FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
            return true;
        }

        var stagedManifest = TryParseStagedManifest(pendingPath, pluginId);
        if (stagedManifest is null)
        {
            _storage.DiscardPendingUpgrade(pluginId);
            FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
            return true;
        }

        if (!FurionPackageIntegrity.Verify(pendingPath, stagedManifest.Entry, stagedTable, out var stagedMismatch))
        {
            _logger.LogError(
                "The staged upgrade of plugin {PluginId} failed integrity verification at {Mismatch}; the previous version is kept and the staged copy is discarded.",
                pluginId,
                stagedMismatch);
            _storage.DiscardPendingUpgrade(pluginId);
            FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
            return true;
        }

        string? backupId = null;
        byte[]? previousIntegrity = null;
        var succeeded = false;
        var appliedPendingUpgrade = false;
        try
        {
            var integrityPath = FurionPackageIntegrity.GetFilePath(_options, _environment, pluginId);
            previousIntegrity = File.Exists(integrityPath) ? await File.ReadAllBytesAsync(integrityPath, cancellationToken).ConfigureAwait(false) : null;
            backupId = _storage.ApplyPendingUpgrade(pluginId);
            appliedPendingUpgrade = backupId is not null;
            var installPath = _storage.GetInstallPath(pluginId);
            var manifestPath = Path.Combine(installPath, FurionDefaults.ManifestFileName);
            FurionPluginManifest? manifest = null;
            string? manifestJson = null;
            if (File.Exists(manifestPath))
            {
                try
                {
                    manifestJson = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
                    manifest = FurionPluginManifestParser.Parse(manifestJson);
                }
                catch (Exception ex) when (ex is FurionPluginPackageException or JsonException or IOException or UnauthorizedAccessException)
                {
                    _logger.LogError(ex, "Failed to read the staged upgrade manifest for plugin {PluginId}; keeping the previous version.", pluginId);
                }
            }

            if (manifest is null)
            {
                if (backupId is not null)
                {
                    _storage.RestoreBackup(pluginId, backupId);
                }

                _storage.DiscardPendingUpgrade(pluginId);
                FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
                _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
                return true;
            }

            if (manifest.Signature is { } signature && manifestJson is not null)
            {
                var verified = await VerifyStagedSignatureAsync(manifest, signature, manifestJson, installPath, cancellationToken).ConfigureAwait(false);
                if (!verified)
                {
                    _logger.LogError(
                        "Staged upgrade of plugin {PluginId} failed author signature verification; the previous version is kept and the staged copy is discarded.",
                        pluginId);
                    if (backupId is not null)
                    {
                        _storage.RestoreBackup(pluginId, backupId);
                    }

                    _storage.DiscardPendingUpgrade(pluginId);
                    FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
                    return true;
                }
            }

            var allowUnsigned = manifest.Signature is null
                && _ledger.IsRestartAllowedUnsigned(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
            var trustStatus = ResolveStagedTrustStatus(manifest);
            if (allowUnsigned)
            {
                trustStatus = FurionPackageTrustStatus.Unsigned;
                _logger.LogInformation(
                    "Staged upgrade of plugin {PluginId} is unsigned and was allowed for this upgrade by an authenticated administrator; the staged copy is applied and recorded as unsigned.",
                    pluginId);
            }
            else if (_options.PluginHost.PackageTrustPolicy is FurionPackageTrustPolicy.Strict
                && trustStatus is not FurionPackageTrustStatus.Trusted)
            {
                _logger.LogError(
                    "Staged upgrade of plugin {PluginId} is not trusted under the strict package trust policy; the previous version is kept and the staged copy is discarded.",
                    pluginId);
                if (backupId is not null)
                {
                    _storage.RestoreBackup(pluginId, backupId);
                }

                _storage.DiscardPendingUpgrade(pluginId);
                FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
                _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
                return true;
            }

            await FurionPackageIntegrity.WriteFromDirectoryAsync(installPath, pluginId, _options, _environment, cancellationToken).ConfigureAwait(false);
            var entry = FurionPluginPackageLayout.ResolveEntry(manifest, installPath, manifest.Entry);
            var upgraded = new FurionPluginRecord
            {
                PluginId = pluginId,
                Manifest = manifest,
                State = previous.State,
                InstallPath = installPath,
                InstalledAtUtc = previous.InstalledAtUtc,
                Entry = entry,
                Failure = previous.Failure,
                Signature = manifest.Signature,
                TrustStatus = trustStatus
            };

            await _save(upgraded).ConfigureAwait(false);
            _replace(pluginId, upgraded);
            _refreshMountCaches?.Invoke();
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
            _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonContract);
            FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
            succeeded = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to apply the staged upgrade for plugin {PluginId}; the previous version is kept and the staged copy is restored to the pending directory for the next startup.", pluginId);
            if (appliedPendingUpgrade)
            {
                try
                {
                    _storage.HoldInstalledForPendingUpgrade(pluginId);
                }
                catch (Exception preserveException) when (preserveException is IOException or UnauthorizedAccessException)
                {
                    _logger.LogError(preserveException, "The staged copy of plugin {PluginId} could not be moved back to the pending directory; the pending-restart entry is removed and the package must be uploaded again.", pluginId);
                    _storage.DiscardPendingUpgrade(pluginId);
                    FurionPackageIntegrity.RemoveStaged(_options, _environment, pluginId);
                    _ledger.RemoveRestart(pluginId, FurionDefaults.PendingRestartReasonUpgrade);
                }
            }

            if (backupId is not null)
            {
                try
                {
                    _storage.RestoreBackup(pluginId, backupId);
                }
                catch (Exception restoreException)
                {
                    _logger.LogError(restoreException, "Failed to restore the previous version of plugin {PluginId}; the staged upgrade stays pending for the next startup.", pluginId);
                }
            }

            try
            {
                await FurionPackageIntegrity.RestoreAsync(_options, _environment, pluginId, previousIntegrity, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception restoreException) when (restoreException is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(restoreException, "Failed to restore the integrity table of plugin {PluginId}; reinstall the previous package before enabling it again.", pluginId);
            }

            return false;
        }

        if (succeeded && backupId is not null)
        {
            _discardBackup(pluginId, backupId);
        }

        return true;
    }

    /// <summary>
    /// 读取待重启升级副本的清单
    /// </summary>
    /// <remarks>
    /// 副本清单缺失或读不出来时按不可用处理，调用方丢弃副本并保留旧版本。
    /// </remarks>
    /// <param name="pendingPath">待重启升级目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>副本清单，不可用为空</returns>
    private FurionPluginManifest? TryParseStagedManifest(string pendingPath, string pluginId)
    {
        var manifestPath = Path.Combine(pendingPath, FurionDefaults.ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            _logger.LogError(
                "The staged upgrade of plugin {PluginId} has no manifest; the previous version is kept and the staged copy is discarded.",
                pluginId);
            return null;
        }

        try
        {
            return FurionPluginManifestParser.Parse(File.ReadAllText(manifestPath));
        }
        catch (Exception ex) when (ex is FurionPluginPackageException or JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.LogError(
                ex,
                "Failed to read the staged upgrade manifest for plugin {PluginId}; the previous version is kept and the staged copy is discarded.",
                pluginId);
            return null;
        }
    }

    /// <summary>
    /// 重验待重启副本的作者签名
    /// </summary>
    /// <remarks>
    /// 复核规范清单与入口程序集摘要，读不出来按验签失败处理。
    /// </remarks>
    /// <param name="manifest">副本清单</param>
    /// <param name="signature">副本签名</param>
    /// <param name="manifestJson">副本清单原文</param>
    /// <param name="installPath">副本安装目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>验签通过返回真</returns>
    private static async Task<bool> VerifyStagedSignatureAsync(FurionPluginManifest manifest, FurionPluginSignature signature, string manifestJson, string installPath, CancellationToken cancellationToken)
    {
        try
        {
            var protocol = new FurionPackageSignatureProtocol();
            var canonicalManifestJson = protocol.CreateCanonicalManifestJson(manifestJson, signature.Version);
            string? entrySha256Hex = null;
            var resolvedEntry = FurionPluginPackageLayout.ResolveEntry(manifest, installPath, manifest.Entry);
            var entryPath = string.IsNullOrEmpty(resolvedEntry) ? null : Path.GetFullPath(Path.Combine(installPath, resolvedEntry));
            if (entryPath is not null && FurionPluginPaths.IsWithin(installPath, entryPath) && File.Exists(entryPath))
            {
                await using var entryStream = File.OpenRead(entryPath);
                entrySha256Hex = await protocol.ComputeEntrySha256HexAsync(entryStream, cancellationToken).ConfigureAwait(false);
            }

            return protocol.Verify(signature, canonicalManifestJson, entrySha256Hex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or FurionPluginPackageException)
        {
            return false;
        }
    }

    /// <summary>
    /// 取待重启副本的信任状态
    /// </summary>
    /// <remarks>
    /// 未签名一律不受信。
    /// 受信只看当前配置的受信作者与受信指纹库。
    /// </remarks>
    /// <param name="manifest">副本清单</param>
    /// <returns>信任状态</returns>
    private FurionPackageTrustStatus ResolveStagedTrustStatus(FurionPluginManifest manifest) =>
        FurionStagedUpgradeTrust.Resolve(manifest, _options, _trustStore);
}
