// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理第三方库静态缓存
/// </summary>
/// <remarks>
/// 清扫目标取 <see cref="FurionCacheEvictionOptions.StaticSweepTargets" /> 配置。
/// 类型名可写成 <c>类型全名, 程序集名</c>，不配置就不清扫。
/// 只剔除键或值引用被卸载插件的条目，目标取不到时只写日志。
/// </remarks>
internal sealed class FurionStaticCacheSweepAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var targets = context.Services.GetService<FurionOptions>()?.CacheEviction?.StaticSweepTargets;
        if (targets is null || targets.Count == 0)
        {
            return;
        }

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var removed = 0;
        foreach (var target in targets)
        {
            var hostType = ResolveTarget(target);
            if (hostType is null)
            {
                logger?.LogDebug("Static sweep target {Target} was not found in the default load context.", target);
                continue;
            }

            try
            {
                removed += SweepStaticFields(hostType, context);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                context.ReportFailure($"static sweep of {target} failed with {exception.GetType().Name}");
                logger?.LogWarning(exception, "Static sweep of {Target} for plugin {PluginId} failed; the assembly may stay referenced until the process restarts.", target, context.PluginId);
            }
        }

        if (removed > 0)
        {
            logger?.LogDebug("Removed {Count} static cache entry or entries of plugin {PluginId} by configured sweep targets.", removed, context.PluginId);
        }
    }

    /// <summary>
    /// 解析配置里的类型名
    /// </summary>
    /// <remarks>
    /// 目标必须位于默认装载上下文，插件程序集里的类型不参与清扫。
    /// </remarks>
    /// <param name="target">配置里的类型名</param>
    /// <returns>目标类型，解析不到返回空</returns>
    private static Type? ResolveTarget(string target)
    {
        var hostType = Type.GetType(target, throwOnError: false)
            ?? FindTypeByName(target);
        if (hostType is null)
        {
            return null;
        }

        return ReferenceEquals(AssemblyLoadContext.GetLoadContext(hostType.Assembly), AssemblyLoadContext.Default)
            ? hostType
            : null;
    }

    /// <summary>
    /// 清扫目标类型静态字段里的插件条目
    /// </summary>
    /// <param name="hostType">目标类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <returns>移除条目数</returns>
    private static int SweepStaticFields(Type hostType, FurionCacheEvictionContext context)
    {
        var loadContext = context.LoadContext;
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

            if (value is null or string)
            {
                continue;
            }

            var store = FindConcurrentStore(value);
            if (store is not null)
            {
                removed += EvictOwnedKeys(store, loadContext);
                continue;
            }

            if (value is IDictionary dictionary)
            {
                if (!IsSafeForConcurrentMutation(dictionary))
                {
                    bool references;
                    try
                    {
                        references = ContainsContextOwnedKeys(dictionary, loadContext);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        continue;
                    }

                    if (references)
                    {
                        context.ReportFailure($"static dictionary {field.DeclaringType?.FullName}.{field.Name} is not thread-safe");
                    }

                    continue;
                }

                removed += EvictOwnedEntries(dictionary, loadContext);
                continue;
            }

            if (ReferencesContext(value, loadContext))
            {
                context.ReportFailure($"static field {field.DeclaringType?.FullName}.{field.Name} references the plugin but is not a supported cache dictionary");
            }
        }

        return removed;
    }
}
