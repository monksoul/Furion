// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件看门狗的放弃调用计数面
/// </summary>
/// <remarks>
/// 事件处理器、健康检查与端点调用超时后计入按插件在途放弃计数。
/// 在途放弃数达到上限时隔离插件，后续端点请求、事件投递与健康检查快速失败。
/// 被放弃任务真正结束后递减，计数不为负。
/// </remarks>
internal static partial class FurionPluginWatchdog
{
    /// <summary>
    /// 记录一次在途放弃调用，达到上限时隔离
    /// </summary>
    /// <remarks>
    /// 放弃发生时调用，被放弃任务结束后由观察方递减。
    /// 隔离只判定一次，重复达到上限不重复记日志与广播。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">被放弃调用所在的阶段</param>
    /// <param name="logger">日志记录器</param>
    internal static void RecordAbandonedInFlight(string pluginId, string phase, ILogger logger)
    {
        var abandonedInFlight = FurionAbandonedInvocationCensus.Increment(pluginId);
        if (abandonedInFlight < FurionAbandonedInvocationCensus.Cap
            || !FurionInvocationTimeoutQuarantine.Quarantine(pluginId))
        {
            return;
        }

        logger.LogError(
            "Plugin {PluginId} has {AbandonedCount} abandoned {Phase} calls still in flight (cap {Cap}); the plugin is quarantined: endpoint requests fail fast, event deliveries to its handlers are skipped and no new health checks are started until the host restarts.",
            pluginId, abandonedInFlight, phase, FurionAbandonedInvocationCensus.Cap);
        _ = FurionWatchdogObservation.QuarantinedAsync(pluginId, FurionDefaults.WatchdogTimeoutCode, phase);
    }

    /// <summary>
    /// 记录一次被放弃调用真正结束
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    internal static void ReleaseAbandonedInFlight(string pluginId) =>
        FurionAbandonedInvocationCensus.Decrement(pluginId);
}
