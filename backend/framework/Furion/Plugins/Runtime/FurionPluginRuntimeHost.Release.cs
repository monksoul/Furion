// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时宿主的插件释放
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 释放插件入口、模块、资源与事件订阅
    /// </summary>
    /// <remarks>
    /// 单步失败只记警告，不阻断后续释放。
    /// </remarks>
    /// <param name="runtime">插件运行时快照</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="releaseDynamicServices">是否释放当前动态服务与事件订阅，默认真</param>
    private async Task ReleaseRuntimeAsync(FurionPluginRuntime runtime, string pluginId, ILogger logger, bool releaseDynamicServices = true)
    {
        try
        {
            await runtime.Resources.DisposeAllAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Disposing resources of plugin {PluginId} failed; the entry instance and load context are still released.",
                pluginId);
        }

        await DisposeModulesAsync(runtime, pluginId, logger);
        try
        {
            await DisposePluginInstanceAsync(runtime.Instance, pluginId, logger, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Disposing the entry of plugin {PluginId} failed; the load context is still unloaded.",
                pluginId);
        }

        if (releaseDynamicServices)
        {
            SafelyRetire(() => _services.GetService<FurionDynamicServiceRegistry>()?.RemovePlugin(pluginId),
                logger, pluginId, "remove dynamic services after release");
        }

        SafelyRetire(() => runtime.EventBus.Dispose(), logger, pluginId, "dispose plugin event subscriptions after release");
        if (releaseDynamicServices && _eventBus is FurionEventBus releasedBus)
        {
            await releasedBus.RemoveAllAsync(pluginId).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 降级保留的运行时
    /// </summary>
    private readonly ConcurrentDictionary<string, (FurionPluginRuntime Runtime, ILogger Logger)> _degradedRuntimes = new(StringComparer.Ordinal);

    /// <summary>
    /// 宿主停止释放回调是否已注册
    /// </summary>
    private int _degradedReleaseWired;

    /// <summary>
    /// 降级保留的运行时数量
    /// </summary>
    internal int DegradedRuntimeCount => _degradedRuntimes.Count;

    /// <summary>
    /// 保留降级运行时并注册宿主停止释放
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="runtime">插件运行时</param>
    /// <param name="logger">日志记录器</param>
    private void RetainDegradedRuntime(string pluginId, FurionPluginRuntime runtime, ILogger logger)
    {
        _degradedRuntimes[pluginId] = (runtime, logger);
        if (Interlocked.Exchange(ref _degradedReleaseWired, 1) != 0)
        {
            return;
        }

        _services.GetService<IHostApplicationLifetime>()?.ApplicationStopped.Register(DisposeDegradedRuntimes);
    }

    /// <summary>
    /// 宿主停止时释放降级运行时
    /// </summary>
    /// <remarks>
    /// 单个运行时释放失败只记警告，不影响其余运行时。
    /// </remarks>
    internal void DisposeDegradedRuntimes()
    {
        foreach (var entry in _degradedRuntimes)
        {
            try
            {
                ReleaseRuntimeAsync(entry.Value.Runtime, entry.Key, entry.Value.Logger).GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                entry.Value.Logger.LogWarning(exception,
                    "Releasing the degraded runtime of plugin {PluginId} while the host stops did not complete.",
                    entry.Key);
            }
        }

        _degradedRuntimes.Clear();
    }
}
