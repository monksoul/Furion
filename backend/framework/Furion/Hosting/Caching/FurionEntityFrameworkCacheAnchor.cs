// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理 EF Core 服务提供者缓存
/// </summary>
/// <remarks>
/// 插件卸载时只剔除归属被卸载插件的条目，宿主与其他插件的条目保留。
/// 宿主未装载 EF Core 时跳过，不计失败。
/// 缓存宿主类型或字段取不到时按缺失目标上报，计入失败。
/// </remarks>
internal sealed class FurionEntityFrameworkCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var cacheHostTypes = ResolveCacheHostTypes(context);
        if (cacheHostTypes.Count == 0)
        {
            ReportMissingOrSkip(context, logger);
            return;
        }

        var removed = 0;
        foreach (var cacheType in cacheHostTypes)
        {
            try
            {
                removed += EvictCacheHost(cacheType, context, context.LoadContext, context.PluginAssembly);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"Entity Framework service provider cache eviction failed with {exception.GetType().Name}");
                logger?.LogWarning(exception,
                    "Clearing Entity Framework service provider cache entries of plugin {PluginId} from {TypeName} failed; the assembly may stay referenced until the process restarts.",
                    context.PluginId, cacheType.AssemblyQualifiedName);
            }
        }

        logger?.LogDebug(
            "Entity Framework service provider cache eviction of plugin {PluginId} inspected {HostCount} cache host or hosts and removed {Removed} entry or entries.",
            context.PluginId, cacheHostTypes.Count, removed);
        ClearSqlitePools(context, logger);
    }

    /// <summary>
    /// 缓存宿主类型取不到时记录缺失目标或跳过
    /// </summary>
    /// <remarks>
    /// EF Core 未装载时跳过，已装载但类型缺失时按缺失目标上报。
    /// </remarks>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void ReportMissingOrSkip(FurionCacheEvictionContext context, ILogger? logger)
    {
        var efLoaded = AssemblyLoadContext.Default.Assemblies
            .Concat(context.LoadContext.Assemblies)
            .Any(static assembly => string.Equals(assembly.GetName().Name, "Microsoft.EntityFrameworkCore",
                StringComparison.OrdinalIgnoreCase));
        if (!efLoaded)
        {
            logger?.LogDebug("Entity Framework Core is not loaded; nothing to clear for plugin {PluginId}.",
                context.PluginId);
            return;
        }

        context.ReportMissingTarget(FurionCacheAnchorTargets.EntityFramework);
        logger?.LogWarning(
            "Entity Framework Core is loaded but {TypeName} was not found; the entity-framework eviction rule cannot clear its service provider cache, so EF-using plugins may stay pinned until the host restarts.",
            FurionCacheAnchorTargets.EntityFramework);
    }

    /// <summary>
    /// 清空插件自带的 SQLite 连接池
    /// </summary>
    /// <remarks>
    /// 连接池不清空会钉住装载上下文，插件程序集无法卸载。
    /// </remarks>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器，空时静默</param>
    private static void ClearSqlitePools(FurionCacheEvictionContext context, ILogger? logger)
    {
        foreach (var assembly in context.LoadContext.Assemblies)
        {
            Type? connectionType;
            try
            {
                connectionType = assembly.GetType("Microsoft.Data.Sqlite.SqliteConnection", throwOnError: false);
            }
            catch (Exception)
            {
                continue;
            }

            var clearAllPools = connectionType?.GetMethod("ClearAllPools", StaticMembers);
            if (clearAllPools is null)
            {
                continue;
            }

            try
            {
                clearAllPools.Invoke(null, null);
                logger?.LogDebug("Cleared SQLite connection pools of plugin {PluginId}.", context.PluginId);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"SQLite connection pool cleanup failed with {exception.GetType().Name}");
                logger?.LogWarning(exception,
                    "Clearing SQLite connection pools of plugin {PluginId} failed; the assembly may stay referenced until the process restarts.",
                    context.PluginId);
            }
        }
    }

    /// <summary>
    /// 解析默认与插件装载上下文里的缓存宿主类型
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <returns>去重后的缓存宿主类型</returns>
    private static IReadOnlyList<Type> ResolveCacheHostTypes(FurionCacheEvictionContext context)
    {
        var types = new List<Type>();
        if (FindTypeByName(FurionCacheAnchorTargets.EntityFramework) is { } defaultType)
        {
            types.Add(defaultType);
        }

        foreach (var assembly in context.LoadContext.Assemblies)
        {
            Type? type;
            try
            {
                type = assembly.GetType(FurionCacheAnchorTargets.EntityFramework, throwOnError: false);
            }
            catch (Exception)
            {
                continue;
            }

            if (type is not null && !types.Contains(type))
            {
                types.Add(type);
            }
        }

        return types;
    }

    /// <summary>
    /// 剔除单份缓存宿主里归属插件的条目
    /// </summary>
    /// <param name="cacheType">缓存宿主类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="pluginAssembly">插件入口程序集</param>
    /// <returns>移除条目数</returns>
    private static int EvictCacheHost(Type cacheType, FurionCacheEvictionContext context, AssemblyLoadContext loadContext, Assembly pluginAssembly)
    {
        var cache = cacheType.GetProperty("Instance", StaticMembers)?.GetValue(null);
        if (cache is null)
        {
            return 0;
        }

        var field = cacheType.GetField("_configurations", InstanceMembers);
        if (field is null)
        {
            context.ReportMissingTarget(cacheType.FullName + "._configurations");
            return 0;
        }

        var shapeFailureReported = false;
        if (!TryReplaceOwnedEntries(
                field,
                cache,
                key =>
                {
                    var property = key.GetType().GetProperty("ContextType", InstanceMembers);
                    if (property is null)
                    {
                        if (!shapeFailureReported)
                        {
                            shapeFailureReported = true;
                            context.ReportFailure($"entity framework service provider cache key {key.GetType().FullName} has no ContextType property");
                        }

                        return false;
                    }

                    return property.GetValue(key) is Type contextType &&
                           (OwnedByContext(contextType, loadContext) || OwnedByAssembly(contextType, pluginAssembly));
                },
                out var removed))
        {
            context.ReportFailure($"entity framework service provider cache {cacheType.FullName}._configurations could not be replaced safely");
            return 0;
        }

        return removed;
    }
}
