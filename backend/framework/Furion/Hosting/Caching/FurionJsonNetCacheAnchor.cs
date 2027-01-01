// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理 Json.NET 类型元数据缓存
/// </summary>
/// <remarks>
/// 目标类型取不到时跳过。
/// </remarks>
internal sealed class FurionJsonNetCacheAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// Json.NET 缓存宿主类型全名
    /// </summary>
    private static readonly string[] s_cacheHostTypeNames =
    [
        FurionCacheAnchorTargets.JsonNetTypeReflector
    ];

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var removed = 0;
        foreach (var typeName in s_cacheHostTypeNames)
        {
            var hostType = FindTypeByName(typeName);
            if (hostType is null)
            {
                continue;
            }

            try
            {
                removed += EvictStaticCaches(hostType, context.LoadContext);
                foreach (var nestedType in hostType.GetNestedTypes(StaticMembers))
                {
                    removed += EvictStaticCaches(nestedType, context.LoadContext);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"Json.NET metadata cache eviction failed with {exception.GetType().Name}");
                logger?.LogWarning(exception, "Clearing Json.NET metadata caches of plugin {PluginId} failed; the assembly may stay referenced until the process restarts.", context.PluginId);
            }
        }

        if (removed > 0)
        {
            logger?.LogDebug("Removed {Count} Json.NET metadata cache entry or entries of plugin {PluginId}.", removed, context.PluginId);
        }

        try
        {
            removed = EvictDefaultSettingsResolverCaches(context.LoadContext);
            if (removed > 0)
            {
                logger?.LogDebug("Removed {Count} Json.NET default serializer setting or cache entry of plugin {PluginId}.", removed, context.PluginId);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure($"Json.NET default serializer eviction failed with {exception.GetType().Name}");
            logger?.LogWarning(exception, "Clearing Json.NET default serializer settings or contract caches of plugin {PluginId} failed; the assembly may stay referenced until the process restarts.", context.PluginId);
        }
    }

    /// <summary>
    /// 清理宿主默认序列化器里的插件设置与契约
    /// </summary>
    /// <remarks>
    /// 默认设置委托属于插件时清掉该委托。
    /// 否则只清契约缓存，转换器与命名策略保持原样。
    /// </remarks>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>清理项数</returns>
    private static int EvictDefaultSettingsResolverCaches(AssemblyLoadContext loadContext)
    {
        var jsonConvertType = FindTypeByName(FurionCacheAnchorTargets.JsonConvert);
        if (jsonConvertType is null)
        {
            return 0;
        }

        var settingsProperty = jsonConvertType.GetProperty("DefaultSettings", StaticMembers);
        var settingsField = jsonConvertType.GetFields(StaticMembers)
            .FirstOrDefault(static field => field.Name.Contains("DefaultSettings", StringComparison.Ordinal));
        var settingsFactory = settingsProperty?.GetValue(null) as Delegate
            ?? settingsField?.GetValue(null) as Delegate;
        if (settingsFactory is null)
        {
            return 0;
        }

        if (DelegateReferencesContext(settingsFactory, loadContext))
        {
            if (settingsProperty?.CanWrite == true)
            {
                settingsProperty.SetValue(null, null);
                return 1;
            }

            if (settingsField is not null)
            {
                settingsField.SetValue(null, null);
                return 1;
            }

            return 0;
        }

        if (settingsFactory.DynamicInvoke() is not { } settings)
        {
            return 0;
        }

        var resolver = settings.GetType().GetProperty("ContractResolver", InstanceMembers)?.GetValue(settings);
        if (resolver is null)
        {
            return 0;
        }

        var removed = 0;
        foreach (var field in resolver.GetType().GetFields(InstanceMembers))
        {
            if (field.GetValue(resolver) is not { } value)
            {
                continue;
            }

            var store = FindConcurrentStore(value);
            if (store is not null)
            {
                removed += EvictOwnedKeys(store, loadContext);
            }
        }

        return removed;
    }

    /// <summary>
    /// 剔除静态字段存储里归属插件的条目
    /// </summary>
    /// <param name="hostType">缓存宿主类型</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>移除条目数</returns>
    private static int EvictStaticCaches(Type hostType, AssemblyLoadContext loadContext)
    {
        var removed = 0;
        foreach (var field in hostType.GetFields(StaticMembers))
        {
            object? value;
            try
            {
                value = field.GetValue(null);
            }
            catch (Exception)
            {
                continue;
            }

            if (value is null)
            {
                continue;
            }

            var store = FindConcurrentStore(value);
            if (store is not null)
            {
                removed += EvictOwnedKeys(store, loadContext);
                continue;
            }

            if (value is IDictionary or IList or Array)
            {
                removed += EvictOwnedEntries(value, loadContext);
            }
        }

        return removed;
    }
}
