// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 登记被放弃的生命周期回调
/// </summary>
/// <remarks>
/// 记下被放弃回调的归属插件与阶段。
/// 最多登记 256 个插件，已登记插件仍可追加阶段。
/// </remarks>
internal static class FurionAbandonedCallbackRegistry
{
    /// <summary>
    /// 登记条目上限
    /// </summary>
    private const int MaxEntries = 256;

    /// <summary>
    /// 登记表同步锁
    /// </summary>
    private static readonly Lock s_syncRoot = new();

    /// <summary>
    /// 插件标识到阶段集合的登记表
    /// </summary>
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> s_entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 登记被放弃的回调
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">生命周期阶段</param>
    internal static void Record(string pluginId, string phase)
    {
        if (string.IsNullOrWhiteSpace(pluginId) || string.IsNullOrWhiteSpace(phase))
        {
            return;
        }

        lock (s_syncRoot)
        {
            if (s_entries.Count >= MaxEntries && !s_entries.ContainsKey(pluginId))
            {
                return;
            }

            s_entries.GetOrAdd(pluginId, static _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal))[phase] = 0;
        }
    }

    /// <summary>
    /// 读取插件被放弃的阶段清单
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>阶段清单，无登记时为空</returns>
    internal static IReadOnlyList<string> GetPhases(string pluginId) =>
        s_entries.TryGetValue(pluginId, out var phases) ? [.. phases.Keys] : [];

    /// <summary>
    /// 移除插件的登记
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Remove(string pluginId) => s_entries.TryRemove(pluginId, out _);
}
