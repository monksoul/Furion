// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理进程级跟踪监听器集合
/// </summary>
/// <remarks>
/// 只摘类型归属被卸载插件的监听器，宿主监听器保持不变。
/// 摘除走 <see cref="Trace.Listeners" /> 的公开移除入口。
/// </remarks>
internal sealed class FurionTraceListenerCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var removed = 0;
        try
        {
            foreach (var listener in Trace.Listeners.Cast<TraceListener>().ToArray())
            {
                if (!OwnedByContext(listener.GetType(), context.LoadContext))
                {
                    continue;
                }

                Trace.Listeners.Remove(listener);
                removed++;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure($"trace listener eviction failed with {exception.GetType().Name}");
            logger?.LogWarning(exception, "Removing trace listeners of plugin {PluginId} failed; the removed plugin assembly may stay referenced until the process restarts.", context.PluginId);
            return;
        }

        logger?.LogDebug("Trace listener eviction of plugin {PluginId} removed {Removed} listener(s).", context.PluginId, removed);
    }
}
