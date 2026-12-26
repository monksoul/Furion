// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件激活与失败隔离
/// </summary>
/// <remarks>
/// 激活前校验包完整性，声明许可时一并校验，安装当次落盘的副本不重算磁盘哈希。
/// 激活失败不抛出，返回失败状态的记录。
/// 取消异常不隔离，直接向调用方传播。
/// </remarks>
internal sealed class FurionPluginActivationService
{
    /// <summary>
    /// 激活上下文
    /// </summary>
    private readonly IFurionPluginActivationContext _context;

    /// <summary>
    /// 事件总线
    /// </summary>
    private readonly FurionEventBus _eventBus;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化激活服务
    /// </summary>
    /// <param name="context">激活上下文</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">任一依赖为空时抛出</exception>
    public FurionPluginActivationService(IFurionPluginActivationContext context, FurionEventBus eventBus, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(logger);
        _context = context;
        _eventBus = eventBus;
        _logger = logger;
    }

    /// <summary>
    /// 激活插件并保存状态
    /// </summary>
    /// <param name="record">待激活插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="verifyIntegrity">是否比对安装目录文件哈希，默认真</param>
    /// <returns>激活后的插件记录，失败时状态为 <see cref="FurionPluginState.Failed" /></returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task<FurionPluginRecord> ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken, bool verifyIntegrity = true)
    {
        try
        {
            FurionInvocationTimeoutQuarantine.Remove(record.PluginId);
            var activationStarted = Stopwatch.GetTimestamp();
            var environment = _context.Environment;
            var integrityTable = FurionPackageIntegrity.Load(_context.Options, environment, record.PluginId);
            if (integrityTable is null)
            {
                if (_context.Options.PluginHost.RequirePackageIntegrity)
                {
                    throw FurionPluginOperationException.IntegrityViolated(record.PluginId, FurionPackageIntegrity.GetFilePath(_context.Options, environment, record.PluginId));
                }

                _logger.LogInformation("Plugin {PluginId} has no integrity table and host policy does not require one; verification skipped.", record.PluginId);
            }
            else if (verifyIntegrity && !FurionPackageIntegrity.Verify(record.InstallPath, record.Entry, integrityTable, out var mismatch))
            {
                if (_context.Options.PluginHost.RequirePackageIntegrity)
                {
                    throw FurionPluginOperationException.IntegrityViolated(record.PluginId, mismatch!);
                }

                _logger.LogWarning("Plugin {PluginId} file {File} failed integrity verification; continuing per host policy.", record.PluginId, mismatch);
            }

            if (record.Manifest.Licensing?.Required == true)
            {
                await VerifyLicenseAsync(record, environment, cancellationToken).ConfigureAwait(false);
            }

            FurionSharedContracts.Refresh(record.PluginId, record.Manifest.SharedContracts, record.InstallPath);
            if (record.Manifest.Shape is FurionPluginShape.Frontend)
            {
                _logger.LogDebug("Plugin {PluginId} is a frontend-only plugin; its static assets mount without runtime activation.", record.PluginId);
            }
            else if (record.Manifest.Process is not null)
            {
                var externalHost = _context.ExternalProcessHost ?? throw new InvalidOperationException("FurionExternalProcessHost is not registered; process plugins cannot be activated.");
                externalHost.UnexpectedExitHandler ??= _context.HandleExternalProcessUnexpectedExitAsync;
                await externalHost.ActivateAsync(record, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _context.Host.ActivateAsync(record, cancellationToken).ConfigureAwait(false);
            }

            _context.SetRecord(record);
            await FurionPluginRegistry.PersistSafelyAsync(record, _context.Store, _logger, cancellationToken);
            FurionMetrics.PluginActivated.Add(1);
            FurionMetrics.PluginActivationDuration.Record(Stopwatch.GetElapsedTime(activationStarted).TotalSeconds);
            await _eventBus.PublishAsync(new FurionPluginActivatedEvent(record.PluginId), CancellationToken.None).ConfigureAwait(false);
            return record;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (ex is FurionSharedContractException { Code: FurionDefaults.PluginContractIncompatibleCode } contractFailure)
            {
                _context.RegisterPendingRestart(record.PluginId, record.Manifest.Version, FurionDefaults.PendingRestartReasonContract);
                _logger.LogWarning("Plugin {PluginId} ships shared contract {Contract} with a different assembly identity than the copy already loaded; the plugin is marked restart-pending instead of permanently failed.", record.PluginId, contractFailure.Contract);
            }

            var failedActivation = _context.Host.ConsumeActivationAttempt(record.PluginId);
            if (failedActivation is { UnloadDeferred: false })
            {
                _context.ScheduleReclamation(record.PluginId, record.Manifest.Version, failedActivation.LoadContextReference);
            }

            FurionMetrics.PluginActivationFailures.Add(1);
            FurionSharedContracts.Remove(record.PluginId);
            FurionAmbientPluginContext.Run(record.PluginId, () =>
                _logger.LogError(ex, "Failed to activate plugin {PluginId}. Re-enable it or reinstall the package to retry.", record.PluginId));
            var failed = record with
            {
                State = FurionPluginState.Failed,
                Failure = (ex is FurionException furionFailure ? FurionErrorCodes.Resolve(record.PluginId, furionFailure) : FurionDefaults.PluginActivationFailedCode) + ": " + FurionFailureDiagnostics.Describe(ex)
            };
            _context.SetRecord(failed);
            await FurionPluginRegistry.PersistSafelyAsync(failed, _context.Store, _logger, CancellationToken.None);
            _context.RefreshMountCaches();
            await _eventBus.RemoveAllAsync(record.PluginId).ConfigureAwait(false);
            await FurionWatchdogObservation.QuarantinedAsync(record.PluginId, ex is FurionException furionException ? FurionErrorCodes.Resolve(record.PluginId, furionException) : FurionDefaults.PluginActivationFailedCode, FurionDefaults.WatchdogStartupPhase);
            await _eventBus.PublishAsync(new FurionPluginFailedEvent(record.PluginId, ex.Message), CancellationToken.None);
            return failed;
        }
    }

    /// <summary>
    /// 许可校验
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginOperationException">许可缺失或校验不通过时抛出</exception>
    private async Task VerifyLicenseAsync(FurionPluginRecord record, IHostEnvironment environment, CancellationToken cancellationToken)
    {
        var licensePath = FurionLicenseVerifier.GetLicensePath(_context.Options, environment, record.PluginId);
        if (!File.Exists(licensePath))
        {
            throw FurionPluginOperationException.LicenseMissing(record.PluginId);
        }

        var document = await File.ReadAllTextAsync(licensePath, cancellationToken).ConfigureAwait(false);
        new FurionLicenseVerifier().Verify(record.PluginId, record.Manifest.Version, document, _context.Options.PluginHost.LicensePublicKey);
    }
}
