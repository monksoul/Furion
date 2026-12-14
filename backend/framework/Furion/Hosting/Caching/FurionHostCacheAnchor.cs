// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Hosting.Caching;

/// <summary>
/// 剔除宿主单例实例缓存里归属插件的条目
/// </summary>
/// <remarks>
/// 只原地改写并发字典与已同步字典，其余字典不改写。
/// 扫描截断也登记失败。
/// </remarks>
internal sealed class FurionHostCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        FurionHostCacheEviction.HostCacheScanResult result;
        try
        {
            result = FurionHostCacheEviction.Evict(context.Services, context.LoadContext, FurionHostCacheEviction.DefaultBudget);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure($"host instance cache eviction failed with {exception.GetType().Name}");
            logger?.LogWarning(exception,
                "Clearing host instance caches of plugin {PluginId} failed; the removed plugin assembly may stay referenced until the process restarts.",
                context.PluginId);
            return;
        }

        foreach (var holder in result.Holders)
        {
            logger?.LogDebug(
                "Host instance cache field {Field} still holds {Count} entry or entries of plugin {PluginId}; a non-concurrent dictionary is left untouched and reported by the host-caches residue probe.",
                holder.Field,
                holder.Count,
                context.PluginId);
        }

        if (result.Holders.Count > 0)
        {
            context.ReportFailure($"{result.Holders.Count} host instance cache field(s) still hold plugin references after eviction");
        }

        if (result.Unverified > 0)
        {
            context.ReportFailure($"{result.Unverified} host instance cache dictionary or dictionaries could not be inspected safely");
        }

        if (result.Truncated)
        {
            context.ReportFailure("host instance cache eviction reached its scan bound");
            logger?.LogDebug(
                "Host instance cache eviction of plugin {PluginId} reached its scan bound after {ScannedObjects} singleton(s); the remaining caches are left to the reclamation window and the pending-restart safety net.",
                context.PluginId,
                result.InspectedObjects);
        }

        logger?.LogDebug(
            "Host instance cache eviction of plugin {PluginId} scanned {ScannedObjects} singleton(s) and {DictionaryCount} dictionary or dictionaries, removed {Removed} entry or entries.",
            context.PluginId,
            result.InspectedObjects,
            result.InspectedDictionaries,
            result.Removed);
    }
}
