// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using static Furion.Hosting.Caching.FurionCacheReflection;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理数据注解验证特性缓存中插件条目的锚点
/// </summary>
/// <remarks>
/// 插件卸载时只剔除归属被卸载插件的条目，宿主与其他插件的条目保留。
/// 目标类型取不到时按必需目标缺失上报，计入剔除失败。
/// </remarks>
internal sealed class FurionDataAnnotationsCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var storeType = FindTypeByName(FurionCacheAnchorTargets.ValidationAttributeStore);
        if (storeType is null)
        {
            context.ReportMissingTarget(FurionCacheAnchorTargets.ValidationAttributeStore);
            return;
        }

        var store = storeType.GetProperty("Instance", StaticMembers)?.GetValue(null);
        if (store is null)
        {
            context.ReportMissingTarget(FurionCacheAnchorTargets.ValidationAttributeStore);
            return;
        }

        var storeField = storeType.GetField("_typeStoreItems", InstanceMembers);
        if (storeField is null)
        {
            context.ReportMissingTarget(FurionCacheAnchorTargets.ValidationAttributeStore);
            return;
        }

        if (!TryReplaceOwnedEntries(storeField, store, key => key is Type type && OwnedByPlugin(type, context), out var removed))
        {
            context.ReportFailure("data annotation validation cache could not be replaced safely");
            return;
        }

        if (removed > 0)
        {
            logger?.LogDebug(
                "Replaced the data annotation validation cache to remove {Count} entry or entries of plugin {PluginId}.",
                removed, context.PluginId);
        }
    }
}
