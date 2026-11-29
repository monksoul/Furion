// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件资源的限时释放守卫
/// </summary>
/// <remarks>
/// 释放挂死或抛异常不会拖住宿主释放流程，重复释放只执行一次。
/// </remarks>
/// <param name="resource">待释放资源，为空或不可释放时直接完成</param>
/// <param name="pluginId">归属插件标识</param>
/// <param name="timeout">单次释放限时</param>
/// <param name="logger">日志记录器</param>
/// <param name="timeProvider">时间提供器</param>
internal sealed class FurionGuardedDisposableResource(
    object resource,
    string pluginId,
    TimeSpan timeout,
    ILogger logger,
    TimeProvider timeProvider) : IAsyncDisposable
{
    /// <summary>
    /// 释放标记，0 未释放，1 已释放
    /// </summary>
    private int _disposed;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, timeout, logger, timeProvider);
        await FurionPluginWatchdog.DisposeResourceAsync(resource, call).ConfigureAwait(false);
    }
}
