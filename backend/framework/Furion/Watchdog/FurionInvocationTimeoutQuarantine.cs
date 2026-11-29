// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件端点调用超时隔离门
/// </summary>
/// <remarks>
/// 连续超时 30 次或在途放弃达上限后进入调用隔离。
/// 隔离后端点请求返回 504，事件投递跳过处理器，健康检查返回不健康说明。
/// 一次正常完成的端点调用即清零超时计数，状态按插件保存且进程内有效。
/// </remarks>
internal static class FurionInvocationTimeoutQuarantine
{
    /// <summary>
    /// 连续超时隔离阈值
    /// </summary>
    internal const int Threshold = 30;

    /// <summary>
    /// 连续超时计数
    /// </summary>
    private static readonly ConcurrentDictionary<string, int> s_timeouts = new(StringComparer.Ordinal);

    /// <summary>
    /// 已隔离插件
    /// </summary>
    private static readonly ConcurrentDictionary<string, byte> s_quarantined = new(StringComparer.Ordinal);

    /// <summary>
    /// 已记录过跳过观测的插件
    /// </summary>
    private static readonly ConcurrentDictionary<string, byte> s_skipObserved = new(StringComparer.Ordinal);

    /// <summary>
    /// 判断插件端点调用是否已隔离
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已隔离返回真</returns>
    internal static bool IsQuarantined(string pluginId) => s_quarantined.ContainsKey(pluginId);

    /// <summary>
    /// 把插件标记为调用隔离
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>新进入隔离时返回真</returns>
    internal static bool Quarantine(string pluginId) => s_quarantined.TryAdd(pluginId, 0);

    /// <summary>
    /// 记录一次超时，达到阈值时隔离
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>新进入隔离时返回真</returns>
    internal static bool RecordTimeout(string pluginId)
    {
        var count = s_timeouts.AddOrUpdate(pluginId, 1, static (_, current) => current + 1);
        return count >= Threshold && s_quarantined.TryAdd(pluginId, 0);
    }

    /// <summary>
    /// 判断本次是否需要记录跳过观测
    /// </summary>
    /// <remarks>
    /// 每个隔离周期只返回真一次。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>本次应记录时返回真</returns>
    internal static bool TryBeginSkipObservation(string pluginId) => s_skipObserved.TryAdd(pluginId, 0);

    /// <summary>
    /// 清零插件的连续超时计数
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Reset(string pluginId) => s_timeouts.TryRemove(pluginId, out _);

    /// <summary>
    /// 清除插件的超时计数与隔离状态
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Remove(string pluginId)
    {
        s_timeouts.TryRemove(pluginId, out _);
        s_quarantined.TryRemove(pluginId, out _);
        s_skipObserved.TryRemove(pluginId, out _);
    }
}
