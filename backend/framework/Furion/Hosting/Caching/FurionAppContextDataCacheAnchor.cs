// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using static Furion.Hosting.Caching.FurionCacheReflection;
using Furion.Plugins.Runtime;
using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清理进程级应用数据槽
/// </summary>
/// <remarks>
/// 只清值引用被卸载插件的槽位，宿主槽位保持不变。
/// 槽位名经反射读取，清值走 <see cref="AppContext.SetData(string, object)" />。
/// <see cref="AppDomain.SetData(string, object)" /> 写入的槽位落在同一个存储里，一并清掉。
/// </remarks>
internal sealed class FurionAppContextDataCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">缓存失效上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var logger = context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);
        var storeField = typeof(AppContext).GetField("s_dataStore", StaticMembers);
        if (storeField?.GetValue(null) is not IDictionary store)
        {
            context.ReportMissingTarget(FurionCacheAnchorTargets.AppContext);
            logger?.LogWarning("The required cache eviction target {TargetType} was not found; the removed plugin assembly may stay referenced until the process restarts.", FurionCacheAnchorTargets.AppContext);
            return;
        }

        var ownedNames = new List<string>();
        try
        {
            lock (store)
            {
                foreach (DictionaryEntry entry in store)
                {
                    if (entry.Key is string name && ReferencesContextGraph(entry.Value, context.LoadContext, 2, out _))
                    {
                        ownedNames.Add(name);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure($"app context data scan failed with {exception.GetType().Name}");
            logger?.LogWarning(exception, "Scanning the application data store of plugin {PluginId} failed; the removed plugin assembly may stay referenced until the process restarts.", context.PluginId);
            return;
        }

        foreach (var name in ownedNames)
        {
            AppContext.SetData(name, null);
        }

        logger?.LogDebug("Application data store eviction of plugin {PluginId} cleared {Removed} slot(s).", context.PluginId, ownedNames.Count);
    }
}
