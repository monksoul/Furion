// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理依赖注入构造函数缓存中的插件类型
/// </summary>
/// <remarks>
/// 只移除键类型属于被卸载装载上下文的条目，宿主与其他插件不受影响。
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

        foreach (var field in typeof(ActivatorUtilities).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
        {
            if (field.GetValue(null) is not { } value)
            {
                continue;
            }

            var cache = value;
            var cacheType = field.FieldType;
            if (cacheType.IsGenericType && cacheType.GetGenericTypeDefinition() == typeof(Lazy<>))
            {
                cache = cacheType.GetProperty("Value")?.GetValue(cache);
                cacheType = cache?.GetType() ?? cacheType;
            }

            if (!cacheType.IsGenericType
                || cacheType.GetGenericTypeDefinition() != typeof(ConcurrentDictionary<,>)
                || cacheType.GetGenericArguments()[0] != typeof(Type)
                || cache is null)
            {
                continue;
            }

            var remove = FindTryRemove(cacheType);
            if (cacheType.GetProperty("Keys")?.GetValue(cache) is not IEnumerable keys || remove is null)
            {
                continue;
            }

            foreach (var key in keys.Cast<object>().ToArray())
            {
                if (key is Type type && context.Owns(type))
                {
                    _ = remove.Invoke(cache, [key, null]);
                    removed++;
                }
            }
        }

        logger?.LogDebug("Removed {Count} ActivatorUtilities constructor cache entry or entries of plugin {PluginId}.",
            removed, context.PluginId);
    }

    /// <summary>
    /// 查找两参数 <c>TryRemove</c> 重载
    /// </summary>
    /// <param name="cacheType">缓存字典类型</param>
    /// <returns>两参数重载，未命中时为空</returns>
    private static MethodInfo? FindTryRemove(Type cacheType) => cacheType
        .GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .FirstOrDefault(static method =>
        {
            if (method.Name != "TryRemove")
            {
                return false;
            }

            var parameters = method.GetParameters();
            return parameters.Length == 2
                   && parameters[0].ParameterType == typeof(Type)
                   && parameters[1].ParameterType.IsByRef;
        });
}
