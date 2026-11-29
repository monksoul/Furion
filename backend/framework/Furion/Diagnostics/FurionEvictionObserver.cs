// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 有界缓冲逐出的指标计数与节流告警
/// </summary>
/// <remarks>
/// 告警同来源 30 秒一次，间隔内满 100 条提前告警。
/// 日志只带计数与来源标签，不含被逐出条目的负载内容。
/// </remarks>
/// <param name="logger">日志记录器，空时只更新指标</param>
/// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
internal sealed class FurionEvictionObserver(ILogger? logger, TimeProvider? timeProvider = null)
{
    /// <summary>
    /// 两次告警之间的最小间隔
    /// </summary>
    private static readonly TimeSpan s_logWindow = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 提前告警的条数阈值
    /// </summary>
    private const long BatchThreshold = 100;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 普通事件环逐出状态
    /// </summary>
    private readonly ThrottleState _eventNormal = new();

    /// <summary>
    /// 关键事件环逐出状态
    /// </summary>
    private readonly ThrottleState _eventCritical = new();

    /// <summary>
    /// 日志环逐出状态
    /// </summary>
    private readonly ThrottleState _logRing = new();

    /// <summary>
    /// 异步日志通道逐出状态
    /// </summary>
    private readonly ThrottleState _logChannel = new();

    /// <summary>
    /// 日志搬移失败告警状态
    /// </summary>
    private readonly ThrottleState _logDrainFailure = new();

    /// <summary>
    /// 记录一次普通事件环逐出
    /// </summary>
    public void EventNormal() => Emit(_eventNormal, "event", "normal");

    /// <summary>
    /// 记录一次关键事件环逐出
    /// </summary>
    public void EventCritical() => Emit(_eventCritical, "event", "critical");

    /// <summary>
    /// 记录一次日志环逐出
    /// </summary>
    public void LogRing() => Emit(_logRing, "log", "ring");

    /// <summary>
    /// 记录一次异步日志通道逐出
    /// </summary>
    public void LogChannel() => LogChannelDropped(1);

    /// <summary>
    /// 记录异步日志通道丢弃条数
    /// </summary>
    /// <param name="count">丢弃条数，非正数时忽略</param>
    public void LogChannelDropped(int count)
    {
        for (var index = 0; index < count; index++)
        {
            Emit(_logChannel, "log", "channel");
        }
    }

    /// <summary>
    /// 记录一次异步日志搬移失败
    /// </summary>
    /// <param name="exception">失败的异常，默认空</param>
    public void LogDrainFailure(Exception? exception = null)
    {
        if (logger is null)
        {
            return;
        }

        lock (_logDrainFailure.Sync)
        {
            var now = _timeProvider.GetUtcNow();
            if (now - _logDrainFailure.LastLoggedAt < s_logWindow)
            {
                return;
            }

            _logDrainFailure.LastLoggedAt = now;
        }

        logger.LogWarning(exception, "Writing a buffered log record failed; the drain loop continues with later records.");
    }

    /// <summary>
    /// 记录一次逐出，累加计数并按需告警
    /// </summary>
    /// <param name="state">来源对应的节流状态</param>
    /// <param name="stream">来源流标签，事件或日志</param>
    /// <param name="ring">来源环标签，普通事件、关键事件、日志环或日志通道</param>
    private void Emit(ThrottleState state, string stream, string ring)
    {
        FurionMetrics.BufferEvicted.Add(1,
            new KeyValuePair<string, object?>("stream", stream),
            new KeyValuePair<string, object?>("ring", ring));

        if (logger is null)
        {
            return;
        }

        long intervalCount;
        long total;
        bool due;
        lock (state.Sync)
        {
            state.Total++;
            total = state.Total;
            var now = _timeProvider.GetUtcNow();
            intervalCount = total - state.LastLoggedTotal;
            due = now - state.LastLoggedAt >= s_logWindow || intervalCount >= BatchThreshold;
            if (due)
            {
                state.LastLoggedAt = now;
                state.LastLoggedTotal = total;
            }
        }

        if (due)
        {
            logger.LogInformation("Bounded {Stream} buffer ring '{Ring}' evicted {IntervalCount} oldest entries since the last notice; cumulative evictions {Total}.", stream, ring, intervalCount, total);
        }
    }

    /// <summary>
    /// 单个来源的逐出累计与节流状态
    /// </summary>
    private sealed class ThrottleState
    {
        /// <summary>
        /// 状态锁
        /// </summary>
        public readonly Lock Sync = new();

        /// <summary>
        /// 累计逐出条数
        /// </summary>
        public long Total;

        /// <summary>
        /// 上次告警时的累计条数
        /// </summary>
        public long LastLoggedTotal;

        /// <summary>
        /// 上次告警时刻
        /// </summary>
        public DateTimeOffset LastLoggedAt = DateTimeOffset.MinValue;
    }
}
