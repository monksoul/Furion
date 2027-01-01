// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理依赖注入构造函数缓存中的插件类型
/// </summary>
/// <remarks>
/// 只移除键类型归属被卸载插件的条目。
/// 装载上下文或入口程序集匹配都算归属，宿主与其他插件不受影响。
/// </remarks>
internal sealed class FurionActivatorUtilitiesCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var removed = 0;
        var matched = false;

        foreach (var field in typeof(ActivatorUtilities).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
        {
            var fieldType = field.FieldType;
            var cacheType = fieldType;
            if (cacheType.IsGenericType && cacheType.GetGenericTypeDefinition() == typeof(Lazy<>))
            {
                cacheType = cacheType.GetGenericArguments()[0];
            }

            if (!cacheType.IsGenericType
                || cacheType.GetGenericTypeDefinition() != typeof(ConcurrentDictionary<,>)
                || cacheType.GetGenericArguments()[0] != typeof(Type))
            {
                continue;
            }

            matched = true;
            if (field.GetValue(null) is not { } cache)
            {
                continue;
            }

            if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(Lazy<>))
            {
                cache = fieldType.GetProperty("Value")?.GetValue(cache);
            }

            if (cache is IDictionary dictionary)
            {
                removed += RemoveMatchingEntries(dictionary, key => key is Type type && OwnedByPlugin(type, context));
            }
        }

        if (!matched)
        {
            context.ReportMissingTarget(FurionCacheAnchorTargets.ActivatorUtilities);
            logger?.LogWarning("The required cache eviction target {TargetType} was not found; the removed plugin assembly may stay referenced until the process restarts.", FurionCacheAnchorTargets.ActivatorUtilities);
            return;
        }

        logger?.LogDebug("Removed {Count} ActivatorUtilities constructor cache entry or entries of plugin {PluginId}.",
            removed, context.PluginId);
    }
}
