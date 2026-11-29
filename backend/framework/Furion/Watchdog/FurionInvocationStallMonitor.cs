// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件端点处理器同步段停滞监视
/// </summary>
/// <remarks>
/// 同步段内的处理器无法取消，停滞超限后插件被隔离。
/// </remarks>
internal static class FurionInvocationStallMonitor
{
    /// <summary>
    /// 按插件登记仍在同步段里的请求记录
    /// </summary>
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<long, DateTimeOffset>> s_syncEntries = new(StringComparer.Ordinal);

    /// <summary>
    /// 全局记录令牌
    /// </summary>
    private static long s_token;

    /// <summary>
    /// 记录一次进入处理器同步段
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="now">当前时间</param>
    /// <returns>本次登记的令牌，离开时原样传回</returns>
    internal static long Enter(string pluginId, DateTimeOffset now)
    {
        var token = Interlocked.Increment(ref s_token);
        var entries = s_syncEntries.GetOrAdd(pluginId, static _ => new ConcurrentDictionary<long, DateTimeOffset>());
        entries[token] = now;
        return token;
    }

    /// <summary>
    /// 记录一次离开处理器同步段
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="token">进入时登记的令牌</param>
    internal static void Leave(string pluginId, long token)
    {
        if (!s_syncEntries.TryGetValue(pluginId, out var entries))
        {
            return;
        }

        entries.TryRemove(token, out _);
        if (entries.IsEmpty)
        {
            s_syncEntries.TryRemove(pluginId, out _);
        }
    }

    /// <summary>
    /// 判断插件处理器同步段是否停滞超限
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="timeout">看门狗限时</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="stalledFor">已滞留时长</param>
    /// <returns>停滞超限时返回真</returns>
    internal static bool TryGetStall(string pluginId, TimeSpan timeout, TimeProvider timeProvider, out TimeSpan stalledFor)
    {
        stalledFor = TimeSpan.Zero;
        if (!s_syncEntries.TryGetValue(pluginId, out var entries) || entries.IsEmpty)
        {
            return false;
        }

        var oldest = DateTimeOffset.MaxValue;
        foreach (var enteredAt in entries.Values)
        {
            if (enteredAt < oldest)
            {
                oldest = enteredAt;
            }
        }

        stalledFor = timeProvider.GetUtcNow() - oldest;
        return stalledFor >= timeout;
    }

    /// <summary>
    /// 清除插件的同步段记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Clear(string pluginId) => s_syncEntries.TryRemove(pluginId, out _);
}
