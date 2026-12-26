// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Plugins.Registry;

/// <summary>
/// 回收插件装载上下文并清理插件目录
/// </summary>
/// <remarks>
/// 调用方必须脱离卸载调用栈等待，否则调用栈仍持有装载上下文时回收不会成功。
/// </remarks>
internal sealed class FurionPluginReclaimer
{
    /// <summary>
    /// 插件文件存储
    /// </summary>
    private readonly IFurionPluginStorage _storage;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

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
    private readonly ILogger<FurionPluginReclaimer> _logger;

    /// <summary>
    /// 卸载窗口内回收探测的等待上限，5 秒
    /// </summary>
    private static readonly TimeSpan s_probeCollectionTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 首次探测后的补探测等待时间
    /// </summary>
    /// <remarks>
    /// 依次为 25 毫秒、250 毫秒和 1 秒。
    /// </remarks>
    private static readonly TimeSpan[] s_followUpProbeDelays =
    [
        TimeSpan.FromMilliseconds(25),
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromSeconds(1)
    ];

    /// <summary>
    /// 立即删除的最大尝试次数，5 次
    /// </summary>
    private const int ImmediateDeleteAttempts = 5;

    /// <summary>
    /// 回收探测计数
    /// </summary>
    private int _probeCollections;

    /// <summary>
    /// 回收探测次数
    /// </summary>
    internal int ProbeCollectionCount => Volatile.Read(ref _probeCollections);

    /// <summary>
    /// 初始化回收器
    /// </summary>
    /// <param name="storage">插件文件存储</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="options">大脑配置</param>
    /// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
    /// <param name="logger">日志记录器，默认空表示不记日志</param>
    /// <exception cref="ArgumentNullException">文件存储、宿主环境或配置为空时抛出</exception>
    public FurionPluginReclaimer(IFurionPluginStorage storage, IHostEnvironment environment, FurionOptions options, TimeProvider? timeProvider = null, ILogger<FurionPluginReclaimer>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(options);
        _storage = storage;
        _environment = environment;
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<FurionPluginReclaimer>.Instance;
    }

    /// <summary>
    /// 检查装载上下文回收并清理残留目录
    /// </summary>
    /// <remarks>
    /// 装载上下文回收后删除目录，最多等到卸载窗口截止。
    /// POSIX 超时仍未回收时尝试立即删除安装目录，数据目录留给待清理流程。
    /// 超时仍未回收时返回未回收结果，由调用方登记待重启。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contextReference">装载上下文弱引用，非运行时插件为空</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>回收结果</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task<FurionReclamationOutcome> ReclaimAsync(string pluginId, WeakReference<AssemblyLoadContext>? contextReference, bool eraseInstall, bool eraseData, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var deadline = _timeProvider.GetUtcNow() + _options.PluginHost.UnloadTimeout;
        var polled = 0;
        var probedFirst = false;
        var probedLast = false;
        var followUpProbeIndex = 0;
        var nextFollowUpProbeAt = DateTimeOffset.MinValue;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (polled > 0)
            {
                await Task.Delay(_options.PluginHost.UnloadPollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }

            polled++;

            if (!FurionPluginLoadContextProbe.IsAlive(contextReference))
            {
                if (await TryFinalizeAsync(pluginId, eraseInstall, eraseData, cancellationToken).ConfigureAwait(false) is { } reconciled)
                {
                    return reconciled;
                }
            }
            else
            {
                var remaining = deadline - _timeProvider.GetUtcNow();
                var finalProbe = probedFirst && !probedLast && remaining <= s_probeCollectionTimeout;
                var followUpProbe = probedFirst
                    && !probedLast
                    && !finalProbe
                    && followUpProbeIndex < s_followUpProbeDelays.Length
                    && _timeProvider.GetUtcNow() >= nextFollowUpProbeAt;
                if (!probedFirst || finalProbe || followUpProbe)
                {
                    Interlocked.Increment(ref _probeCollections);
                    var folded = false;
                    bool collected;
                    if (finalProbe || followUpProbe)
                    {
                        collected = await FurionPluginUnloadCollection.CollectForFileReleaseAsync(cancellationToken).ConfigureAwait(false);
                        if (followUpProbe)
                        {
                            followUpProbeIndex++;
                            nextFollowUpProbeAt = _timeProvider.GetUtcNow() + s_followUpProbeDelays[Math.Min(followUpProbeIndex, s_followUpProbeDelays.Length - 1)];
                        }
                    }
                    else
                    {
                        var outcome = await FurionPluginUnloadCollection.CollectForReclaimProbeAsync(ProbeWait(deadline), cancellationToken).ConfigureAwait(false);
                        collected = outcome.Succeeded;
                        folded = outcome.Throttled;
                    }

                    if (folded)
                    {
                        if (FurionPluginLoadContextProbe.IsAlive(contextReference))
                        {
                            collected = await FurionPluginUnloadCollection.CollectForFileReleaseAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogDebug("The first reclamation probe of plugin {PluginId} reused the throttle window; one unthrottled collection confirms whether the context can already be released.", pluginId);
                        }
                        else
                        {
                            collected = true;
                        }
                    }

                    if (!probedFirst)
                    {
                        probedFirst = true;
                        nextFollowUpProbeAt = _timeProvider.GetUtcNow() + s_followUpProbeDelays[0];
                    }
                    else if (!folded && !followUpProbe)
                    {
                        probedLast = true;
                    }

                    if (!folded && !collected)
                    {
                        _logger.LogDebug("A reclamation probe of plugin {PluginId} did not finish within its wait limit; polling continues.", pluginId);
                    }
                }
            }

            if (_timeProvider.GetUtcNow() >= deadline)
            {
                if (FurionPluginLoadContextProbe.IsAlive(contextReference))
                {
                    if (!OperatingSystem.IsWindows() && eraseInstall)
                    {
                        _ = await ReclaimImmediatelyAsync(pluginId, eraseData: false, cancellationToken).ConfigureAwait(false);
                    }

                    return FurionReclamationOutcome.ContextNotReclaimed;
                }

                return await TryFinalizeAsync(pluginId, eraseInstall, eraseData, cancellationToken).ConfigureAwait(false)
                    ?? FurionReclamationOutcome.Timeout;
            }
        }
    }

    /// <summary>
    /// 计算本次回收探测的等待上限
    /// </summary>
    /// <param name="deadline">卸载窗口截止时刻</param>
    /// <returns>等待上限</returns>
    private TimeSpan ProbeWait(DateTimeOffset deadline)
    {
        var remaining = deadline - _timeProvider.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return remaining < s_probeCollectionTimeout ? remaining : s_probeCollectionTimeout;
    }

    /// <summary>
    /// 装载上下文已回收后按需删除目录
    /// </summary>
    /// <remarks>
    /// 安装目录删除失败返回空。
    /// 数据目录删除失败返回超时。
    /// 两项都不要求删除时返回没有需要删除的目录。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="eraseInstall">为真时删除安装目录</param>
    /// <param name="eraseData">为真时删除插件数据目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除结果，安装目录锁定返回空</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task<FurionReclamationOutcome?> TryFinalizeAsync(string pluginId, bool eraseInstall, bool eraseData, CancellationToken cancellationToken)
    {
        var removed = false;
        if (eraseInstall)
        {
            if (!await TryRemoveFilesAsync(pluginId, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            removed = true;
        }

        if (eraseData)
        {
            if (!TryRemoveDataDirectory(pluginId))
            {
                return FurionReclamationOutcome.Timeout;
            }

            removed = true;
        }

        return removed ? FurionReclamationOutcome.Removed : FurionReclamationOutcome.NothingToRemove;
    }

    /// <summary>
    /// 不等待装载上下文回收，立即删除残留目录
    /// </summary>
    /// <remarks>
    /// 仍锁定即返回超时，交由待清理清单处理。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="eraseData">为真时一并删除插件数据目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回已删除，仍锁定返回超时</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task<FurionReclamationOutcome> ReclaimImmediatelyAsync(string pluginId, bool eraseData, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);

        for (var attempt = 0; attempt < ImmediateDeleteAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryRemoveFilesAsync(pluginId, cancellationToken).ConfigureAwait(false))
            {
                return !eraseData || TryRemoveDataDirectory(pluginId)
                    ? FurionReclamationOutcome.Removed
                    : FurionReclamationOutcome.Timeout;
            }

            if (attempt + 1 < ImmediateDeleteAttempts)
            {
                await Task.Delay(_options.PluginHost.UnloadPollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }

        return FurionReclamationOutcome.Timeout;
    }

    /// <summary>
    /// 删除插件安装目录
    /// </summary>
    /// <remarks>
    /// 删除失败时先释放目录内仍被映射的原生库再重试一次。
    /// 调用方必须确认装载上下文已回收。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回真，目录仍锁定返回假</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task<bool> TryRemoveFilesAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (await TryDeleteInstallDirectoryAsync(pluginId, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        if (ReleaseNativeLibraries(pluginId) == 0)
        {
            return false;
        }

        return await TryDeleteInstallDirectoryAsync(pluginId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 删除插件安装目录一次
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除成功返回真，目录仍锁定返回假</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task<bool> TryDeleteInstallDirectoryAsync(string pluginId, CancellationToken cancellationToken)
    {
        try
        {
            await _storage.DeleteAsync(pluginId, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Plugin {PluginId} files are still locked; reclamation retries.", pluginId);
            return false;
        }
    }

    /// <summary>
    /// 释放插件安装目录里仍被映射的原生库
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已释放的原生库数，取不到安装目录时为零</returns>
    private int ReleaseNativeLibraries(string pluginId)
    {
        string installPath;
        try
        {
            installPath = _storage.GetInstallPath(pluginId);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return 0;
        }

        var (released, remaining) = FurionNativeLibraryRelease.Release(installPath);
        if (remaining.Count > 0)
        {
            _logger.LogWarning(
                "Native libraries of plugin {PluginId} stay mapped after release: {Libraries}; a host restart finishes the cleanup.",
                pluginId,
                string.Join(", ", remaining));
        }

        return released;
    }

    /// <summary>
    /// 删除插件数据目录
    /// </summary>
    /// <remarks>
    /// 删除失败由待清理清单重试。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已删除或无需删除返回真，其余返回假</returns>
    /// <exception cref="ArgumentException">插件标识非法或解析到数据目录之外时抛出</exception>
    public bool TryRemoveDataDirectory(string pluginId)
    {
        if (!FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException($"Plugin id '{pluginId}' is not a valid plugin identifier.", nameof(pluginId));
        }

        if (FurionPluginIds.IsReservedDataDirectoryName(pluginId))
        {
            _logger.LogError("Refused to delete the brain-owned data directory '{PluginId}'; the plugin id collides with an internal ledger name.", pluginId);
            return true;
        }

        var dataRoot = Path.Combine(_environment.ContentRootPath, _options.PluginHost.DataDirectory);
        var dataDirectory = Path.Combine(dataRoot, pluginId);
        if (!FurionPluginPaths.IsWithin(dataRoot, dataDirectory))
        {
            throw new ArgumentException($"Plugin id '{pluginId}' resolves outside the plugin data directory.", nameof(pluginId));
        }

        if (!Directory.Exists(dataDirectory))
        {
            return true;
        }

        try
        {
            Directory.Delete(dataDirectory, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Failed to delete data directory of uninstalled plugin {PluginId}; the pending cleanup sweep will retry it.", pluginId);
            return false;
        }
    }
}
