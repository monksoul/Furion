// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理宿主静态事件与静态回调
/// </summary>
/// <remarks>
/// 插件订阅进程级静态事件后会被钉住，卸载时必须清理。
/// 只剔除属于被卸载插件的处理器，其他订阅者保留。
/// </remarks>
internal sealed class FurionStaticCallbackAnchor : IFurionCacheAnchor
{
    /// <summary>
    /// 静态事件宿主类型与实例标记
    /// </summary>
    private static readonly (string TypeName, bool Instance)[] s_eventHosts =
    [
        ("System.AppDomain", true),
        ("System.Threading.Tasks.TaskScheduler", false),
        ("System.Console", false)
    ];

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var removed = 0;
        foreach (var (typeName, instance) in s_eventHosts)
        {
            var hostType = FindTypeByName(typeName);
            if (hostType is null)
            {
                continue;
            }

            var target = instance ? AppDomain.CurrentDomain : null;
            foreach (var field in hostType.GetFields(StaticMembers | BindingFlags.Instance))
            {
                if (!typeof(Delegate).IsAssignableFrom(field.FieldType) || field.IsStatic == instance)
                {
                    continue;
                }

                try
                {
                    removed += EvictHandlers(field, target, context.LoadContext);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger?.LogDebug(exception, "Removing plugin {PluginId} handlers from {TypeName}.{FieldName} failed; the assembly may stay referenced until the process restarts.", context.PluginId, typeName, field.Name);
                }
            }
        }

        if (removed > 0)
        {
            logger?.LogDebug("Removed {Count} static event handler or handlers of plugin {PluginId}.", removed, context.PluginId);
        }
    }

    /// <summary>
    /// 剔除单个委托字段里属于插件的处理器
    /// </summary>
    /// <param name="field">委托字段</param>
    /// <param name="target">字段所在实例，静态字段为空</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>移除处理器数</returns>
    private static int EvictHandlers(FieldInfo field, object? target, AssemblyLoadContext loadContext)
    {
        if (field.GetValue(target) is not Delegate handlers)
        {
            return 0;
        }

        var remaining = RemoveOwnedHandlers(handlers, loadContext);
        if (ReferenceEquals(remaining, handlers))
        {
            return 0;
        }

        field.SetValue(target, remaining);
        return handlers.GetInvocationList().Length - (remaining?.GetInvocationList().Length ?? 0);
    }
}
