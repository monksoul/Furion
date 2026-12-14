// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Hosting.Caching;

/// <summary>
/// 删除宿主内存缓存中归属插件的条目
/// </summary>
/// <remarks>
/// 只删除归属插件的条目，不整体清空缓存。
/// 扫描超时或遇到无法读取的缓存时登记失败。
/// </remarks>
internal sealed class FurionMemoryCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var result = FurionMemoryCacheEviction.Scan(
            context.Services,
            context.LoadContext,
            FurionMemoryCacheEviction.DefaultBudget,
            mutate: true);
        if (result.Failures > 0)
        {
            context.ReportFailure($"{result.Failures} host memory cache scan or removal operation(s) failed");
        }

        if (result.Truncated)
        {
            context.ReportFailure("host memory cache scan reached its time budget before all entries were inspected");
        }

        logger?.LogDebug(
            "Memory cache eviction of plugin {PluginId} inspected {CacheCount} cache(s), found {Retained} owned entry or entries and removed {Removed}.",
            context.PluginId,
            result.Caches,
            result.Retained,
            result.Removed);
    }
}
