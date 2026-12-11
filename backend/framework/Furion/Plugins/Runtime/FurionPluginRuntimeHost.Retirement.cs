// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时的退役判定与归因
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 判断缓存驱逐不完整时是否请求卸载
    /// </summary>
    /// <remarks>
    /// 驱逐完整才请求卸载。
    /// </remarks>
    /// <param name="cacheEvictionIncomplete">缓存驱逐是否有后台锚点未结束</param>
    /// <returns>需要请求卸载返回真</returns>
    internal static bool ShouldUnloadAfterIncompleteEviction(bool cacheEvictionIncomplete) => !cacheEvictionIncomplete;

    /// <summary>
    /// 隔离插件动态服务并返回旧容器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被隔离的自有容器，无容器时为空</returns>
    private IServiceProvider? QuarantineDynamicServices(string pluginId)
    {
        return _services.GetService<FurionDynamicServiceRegistry>() is { } dynamicServices
            ? dynamicServices.QuarantineAndCapture(pluginId)
            : null;
    }

    /// <summary>
    /// 记录待重启插件的装载上下文未回收指标
    /// </summary>
    /// <remarks>
    /// 卸载与禁用登记待重启时装载上下文仍存活。其他原因不计数。
    /// </remarks>
    /// <param name="reason">待重启原因</param>
    internal static void RecordUnloadRestartPending(string reason)
    {
        if (reason is FurionDefaults.PendingRestartReasonUnload or FurionDefaults.PendingRestartReasonDisable)
        {
            FurionMetrics.PluginUnloadContextLeaked.Add(1);
        }
    }

    /// <summary>
    /// 读取并清空插件在途废弃调用数
    /// </summary>
    /// <remarks>
    /// 先读后删，退役日志据此归因废弃回调。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>读取到的在途废弃调用数</returns>
    internal static int DrainAbandonedInvocationCount(string pluginId)
    {
        var count = FurionAbandonedInvocationCensus.Count(pluginId);
        FurionAbandonedInvocationCensus.Clear(pluginId);
        return count;
    }
}
