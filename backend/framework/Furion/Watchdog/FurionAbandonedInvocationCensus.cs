// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件在途放弃调用计数
/// </summary>
/// <remarks>
/// 按插件统计在途放弃数，达到上限后由调用方隔离插件。
/// 被放弃的任务真正结束时递减，计数不为负。
/// </remarks>
internal static class FurionAbandonedInvocationCensus
{
    /// <summary>
    /// 单插件在途放弃调用上限
    /// </summary>
    internal const int Cap = 8;

    /// <summary>
    /// 按插件记录在途放弃调用数
    /// </summary>
    private static readonly ConcurrentDictionary<string, int> s_inFlight = new(StringComparer.Ordinal);

    /// <summary>
    /// 记录一次放弃并返回在途数
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>记录后的在途放弃数</returns>
    internal static int Increment(string pluginId) =>
        s_inFlight.AddOrUpdate(pluginId, 1, static (_, current) => current + 1);

    /// <summary>
    /// 记录一次被放弃调用结束
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Decrement(string pluginId)
    {
        while (true)
        {
            if (!s_inFlight.TryGetValue(pluginId, out var current))
            {
                return;
            }

            if (current <= 1)
            {
                if (s_inFlight.TryRemove(new KeyValuePair<string, int>(pluginId, current)))
                {
                    return;
                }

                continue;
            }

            if (s_inFlight.TryUpdate(pluginId, current - 1, current))
            {
                return;
            }
        }
    }

    /// <summary>
    /// 读取插件当前在途放弃数
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>在途放弃数</returns>
    internal static int Count(string pluginId) => s_inFlight.GetValueOrDefault(pluginId, 0);

    /// <summary>
    /// 清除插件的在途放弃计数
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Clear(string pluginId) => s_inFlight.TryRemove(pluginId, out _);
}
