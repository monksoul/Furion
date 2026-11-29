// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Registry;
using Furion.Web.Frontend;
using System.Globalization;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件启动宿主服务，激活全部已启用插件
/// </summary>
internal sealed class FurionPluginStartupHost : IHostedService
{
    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 重启时等待旧实例退出的上限
    /// </summary>
    private static readonly TimeSpan s_restartParentWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionPluginStartupHost> _logger;

    /// <summary>
    /// 根前端深链回退，未装配时为空
    /// </summary>
    private readonly FurionRootMountFallback? _fallback;

    /// <summary>
    /// 启动横幅计时状态
    /// </summary>
    private readonly FurionStartupBannerState _bannerState;

    /// <summary>
    /// 自动发现中枢，空时不等待后台退役
    /// </summary>
    private readonly FurionDiscoveryHub? _discovery;

    /// <summary>
    /// 缓存驱逐选项，空时按已启用处理
    /// </summary>
    private readonly FurionCacheEvictionOptions? _cacheEvictionOptions;

    /// <summary>
    /// 初始化插件启动宿主服务
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="fallback">根前端深链回退，默认空时不挂深链后备</param>
    /// <param name="bannerState">启动横幅计时状态，默认空时新建仅供本实例使用</param>
    /// <param name="discovery">自动发现中枢，默认空时不等待后台退役</param>
    /// <param name="cacheEvictionOptions">缓存驱逐选项，默认空时按已启用处理</param>
    /// <exception cref="ArgumentNullException">插件注册中心或日志记录器为空时抛出</exception>
    public FurionPluginStartupHost(IFurionPluginRegistry registry, ILogger<FurionPluginStartupHost> logger, FurionRootMountFallback? fallback = null, FurionStartupBannerState? bannerState = null, FurionDiscoveryHub? discovery = null, FurionCacheEvictionOptions? cacheEvictionOptions = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);
        _registry = registry;
        _logger = logger;
        _fallback = fallback;
        _bannerState = bannerState ?? new FurionStartupBannerState();
        _discovery = discovery;
        _cacheEvictionOptions = cacheEvictionOptions;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _bannerState.MarkStarted();
        AuditCacheEvictionRuntimeRange();
        var lifecycle = (IFurionPluginRegistryLifecycle)_registry;
        await lifecycle.InitializeAsync(cancellationToken);
        await lifecycle.SweepPendingCleanupAsync(cancellationToken);
        await lifecycle.ActivatePendingAsync(cancellationToken);
        await lifecycle.SweepPendingCleanupAsync(cancellationToken);
        ScheduleRestartParentSweep(lifecycle);
        _fallback?.Synchronize();
    }

    /// <summary>
    /// 启动时校验一次缓存驱逐规则的运行时区间
    /// </summary>
    /// <remarks>
    /// 缓存驱逐关闭时不校验，越界只告警一次。
    /// </remarks>
    private void AuditCacheEvictionRuntimeRange()
    {
        if (_cacheEvictionOptions?.CacheEvictionEnabled != false)
        {
            FurionCacheEvictionRuntimeAudit.Default.ReportOutOfRangeOnce(_logger);
        }
    }

    /// <summary>
    /// 旧实例退出后再清扫一次残留
    /// </summary>
    /// <param name="lifecycle">插件注册中心生命周期</param>
    private void ScheduleRestartParentSweep(IFurionPluginRegistryLifecycle lifecycle)
    {
        var raw = Environment.GetEnvironmentVariable(FurionHostLifecycle.RestartParentProcessIdEnvironmentVariable);
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parentPid) || parentPid <= 0)
        {
            return;
        }

        FurionBackgroundTask.Observe(SweepAfterParentExitAsync(lifecycle, parentPid), _logger, "restart-parent-residue-sweep");
    }

    /// <summary>
    /// 等旧实例退出后清扫残留
    /// </summary>
    /// <param name="lifecycle">插件注册中心生命周期</param>
    /// <param name="parentPid">旧实例进程号</param>
    private static async Task SweepAfterParentExitAsync(IFurionPluginRegistryLifecycle lifecycle, int parentPid)
    {
        if (Process.TryGetProcessById(parentPid, out var parent))
        {
            using (parent)
            {
                using var timeout = new CancellationTokenSource(s_restartParentWait);
                try
                {
                    await parent.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }

        await lifecycle.SweepPendingCleanupAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_discovery is not null)
        {
            await _discovery.DrainDeferredRetirementsAsync(cancellationToken).ConfigureAwait(false);
        }

        var lifecycle = (IFurionPluginRegistryLifecycle)_registry;
        await lifecycle.ShutdownAsync(cancellationToken);
        _logger.LogInformation("Furion plugin shutdown completed.");
    }
}
