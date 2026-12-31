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
    private static readonly ConcurrentDictionary<string, StallState> s_syncEntries = new(StringComparer.Ordinal);

    /// <summary>
    /// 记录一次进入处理器同步段
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="now">当前时间</param>
    /// <returns>本次登记的本地令牌，离开时原样传回</returns>
    internal static long Enter(string pluginId, DateTimeOffset now)
    {
        var state = s_syncEntries.GetOrAdd(pluginId, static _ => new StallState());
        var token = Interlocked.Increment(ref state.Sequence);
        state.Entries[token] = now;
        return token;
    }

    /// <summary>
    /// 记录一次离开处理器同步段
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="token">进入时登记的令牌</param>
    internal static void Leave(string pluginId, long token)
    {
        if (!s_syncEntries.TryGetValue(pluginId, out var state))
        {
            return;
        }

        state.Retired[token] = 0;
        _ = state.Entries.TryRemove(token, out _);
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
        if (!s_syncEntries.TryGetValue(pluginId, out var state))
        {
            return false;
        }

        var sequence = Volatile.Read(ref state.Sequence);
        var index = Volatile.Read(ref state.Head);
        while (index < sequence)
        {
            index++;
            if (state.Retired.TryGetValue(index, out _))
            {
                _ = state.Retired.TryRemove(index, out _);
                AdvanceHead(state, index);
                continue;
            }

            if (state.Entries.TryGetValue(index, out var enteredAt))
            {
                stalledFor = timeProvider.GetUtcNow() - enteredAt;
                return stalledFor >= timeout;
            }

            return false;
        }

        AdvanceHead(state, index);
        return false;
    }

    /// <summary>
    /// 推进已判定过的本地序号
    /// </summary>
    /// <param name="state">插件登记状态</param>
    /// <param name="position">新的已判定位置</param>
    private static void AdvanceHead(StallState state, long position)
    {
        var current = Volatile.Read(ref state.Head);
        while (position > current)
        {
            var observed = Interlocked.CompareExchange(ref state.Head, position, current);
            if (observed == current)
            {
                return;
            }

            current = observed;
        }
    }

    /// <summary>
    /// 清除插件的同步段记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Clear(string pluginId) => s_syncEntries.TryRemove(pluginId, out _);

    /// <summary>
    /// 单个插件的同步段登记状态
    /// </summary>
    private sealed class StallState
    {
        /// <summary>
        /// 本地序号，只增不减
        /// </summary>
        public long Sequence;

        /// <summary>
        /// 已判定过的最早位置，只增不减
        /// </summary>
        public long Head;

        /// <summary>
        /// 本地序号到进入时刻的映射
        /// </summary>
        public ConcurrentDictionary<long, DateTimeOffset> Entries { get; } = new();

        /// <summary>
        /// 已离开但尚未推进头指针的本地序号
        /// </summary>
        public ConcurrentDictionary<long, byte> Retired { get; } = new();
    }
}
