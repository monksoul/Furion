// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;
using System.Diagnostics.Metrics;

namespace Furion.Tests;

/// <summary>
/// 有界缓冲逐出可观测与事件序列化缓冲池化的测试
/// </summary>
/// <remarks>
/// 覆盖事件环、关键事件环、日志环与异步日志通道满后逐出的计数与节流告警。
/// 序列化缓冲经 ArrayPool 复用，验证单次发布不按发布分配四千字节数组。
/// </remarks>
public sealed class FurionBufferEvictionTests
{
    /// <summary>
    /// 验证普通事件环覆盖最旧条目时递增 event/normal 逐出计数
    /// </summary>
    [Test]
    public async Task EventBuffer_NormalRing_EvictionIsCounted()
    {
        using var probe = new EvictionProbe();
        var observer = new FurionEvictionObserver(null);
        var buffer = new FurionEventBuffer(1005, observer);

        for (var index = 0; index < 5; index++)
        {
            AppendEvent(buffer, LogLevel.Information, index);
        }

        var before = probe.Count("event", "normal");
        AppendEvent(buffer, LogLevel.Information, 999);

        await Assert.That(probe.Count("event", "normal")).IsEqualTo(before + 1);
        await Assert.That(buffer.Count).IsEqualTo(5);
    }

    /// <summary>
    /// 验证关键事件环覆盖最旧条目时递增 event/critical 逐出计数
    /// </summary>
    [Test]
    public async Task EventBuffer_CriticalRing_EvictionIsCounted()
    {
        using var probe = new EvictionProbe();
        var observer = new FurionEvictionObserver(null);
        var buffer = new FurionEventBuffer(5, observer);

        for (var index = 0; index < 5; index++)
        {
            AppendEvent(buffer, LogLevel.Warning, index);
        }

        var before = probe.Count("event", "critical");
        AppendEvent(buffer, LogLevel.Warning, 999);

        await Assert.That(probe.Count("event", "critical")).IsEqualTo(before + 1);
        await Assert.That(buffer.Count).IsEqualTo(4);
    }

    /// <summary>
    /// 验证日志环覆盖最旧条目时递增 log/ring 逐出计数
    /// </summary>
    [Test]
    public async Task LogBuffer_Ring_EvictionIsCounted()
    {
        using var probe = new EvictionProbe();
        var observer = new FurionEvictionObserver(null);
        var buffer = new FurionLogBuffer(5, observer);

        for (var index = 0; index < 5; index++)
        {
            buffer.Append(Log(index));
        }

        var before = probe.Count("log", "ring");
        buffer.Append(Log(999));

        await Assert.That(probe.Count("log", "ring")).IsEqualTo(before + 1);
        await Assert.That(buffer.Count).IsEqualTo(5);
    }

    /// <summary>
    /// 验证异步日志通道写满 DropOldest 时递增 log/channel 逐出计数
    /// </summary>
    [Test]
    public async Task LogChannel_DropOldest_EvictionIsCounted()
    {
        using var probe = new EvictionProbe();
        var observer = new FurionEvictionObserver(null);
        using var provider = new FurionBufferLoggerProvider(new FurionLogBuffer(8), TimeProvider.System, observer, startDrain: false);

        for (var index = 0; index < FurionBufferLoggerProvider.ChannelCapacity; index++)
        {
            provider.Enqueue(Log(index));
        }

        var before = probe.Count("log", "channel");
        const int extra = 10;
        for (var index = 0; index < extra; index++)
        {
            provider.Enqueue(Log(1000 + index));
        }

        await Task.CompletedTask;
        await Assert.That(probe.Count("log", "channel")).IsEqualTo(before + extra);
    }

    /// <summary>
    /// 验证逐出提示按批量节流，不按每条逐出刷屏
    /// </summary>
    [Test]
    public async Task Eviction_NoticeIsThrottled()
    {
        var logger = new CapturingLogger();
        var observer = new FurionEvictionObserver(logger);
        var buffer = new FurionEventBuffer(5, observer);

        for (var index = 0; index < 500; index++)
        {
            AppendEvent(buffer, LogLevel.Warning, index);
        }

        await Assert.That(logger.Messages).IsNotEmpty();
        await Assert.That(logger.Messages.Count < 500).IsTrue().Because($"logged {logger.Messages.Count} notices for 500 evictions");
    }

    /// <summary>
    /// 验证序列化热路径不按发布分配四千字节数组
    /// </summary>
    [Test]
    public async Task SerializePayload_DoesNotRentFourKbArrayPerCall()
    {
        FurionEventBuffer.SerializePayload(new { Value = 1 });

        var before = GC.GetAllocatedBytesForCurrentThread();
        const int calls = 1000;
        for (var index = 0; index < calls; index++)
        {
            FurionEventBuffer.SerializePayload(new { Value = index });
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated < calls * 4096).IsTrue().Because($"allocated {allocated} bytes across {calls} calls");
    }

    /// <summary>
    /// 向事件缓冲追加一条测试事件
    /// </summary>
    /// <param name="buffer">事件缓冲</param>
    /// <param name="level">事件级别</param>
    /// <param name="index">序号</param>
    private static void AppendEvent(FurionEventBuffer buffer, LogLevel level, int index)
    {
        buffer.Append(new FurionEventRecord(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "test-plugin",
            "TestEvent",
            level,
            "event-" + index,
            "{}"));
    }

    /// <summary>
    /// 验证超大日志消息入库前被截断到固定上限
    /// </summary>
    [Test]
    public async Task LogBuffer_AppendOversizedMessage_TruncatesToLimit()
    {
        var buffer = new FurionLogBuffer(4);
        buffer.Append(new FurionLogRecord(Guid.NewGuid(), DateTimeOffset.UtcNow, LogLevel.Error, new string('x', FurionLogBuffer.MaxMessageChars + 1024), "test", null));

        var page = buffer.Query(null, null, null, 1, 1);
        var record = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(record.Message).Length().IsEqualTo(FurionLogBuffer.MaxMessageChars);
    }

    /// <summary>
    /// 验证超大页码查询不因偏移量溢出抛异常
    /// </summary>
    [Test]
    public async Task LogBuffer_QueryWithHugePage_ReturnsEmpty()
    {
        var buffer = new FurionLogBuffer(4);
        buffer.Append(Log(1));

        var page = buffer.Query(null, null, null, int.MaxValue, 100);

        await Assert.That(page.Items).IsEmpty();
    }

    /// <summary>
    /// 验证日志环在万级写入后仍保持容量上限
    /// </summary>
    /// <remarks>
    /// 写入量远超容量，环内条目数等于容量，最旧的被逐出而不是无限增长。
    /// </remarks>
    [Test]
    public async Task LogBuffer_UnderFlood_KeepsCapacity()
    {
        const int capacity = 128;
        var buffer = new FurionLogBuffer(capacity);

        for (var index = 0; index < 10_000; index++)
        {
            buffer.Append(Log(index));
        }

        await Assert.That(buffer.Count).IsEqualTo(capacity);
        var latest = buffer.Query(null, null, "log-9999", 1, 10);
        await Assert.That(latest.Items).HasSingleItem();
    }

    /// <summary>
    /// 构造一条测试日志记录
    /// </summary>
    /// <param name="index">序号</param>
    /// <returns>日志记录</returns>
    private static FurionLogRecord Log(int index) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, LogLevel.Information, "log-" + index, "test", null);

    /// <summary>
    /// 采集 Information 日志的记录器
    /// </summary>
    private sealed class CapturingLogger : ILogger
    {
        /// <summary>
        /// 收到的 Information 消息
        /// </summary>
        public List<string> Messages { get; } = new();

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Information)
            {
                Messages.Add(formatter(state, exception));
            }
        }
    }

    /// <summary>
    /// 采集 furion.buffer.evicted 指标测量的探针
    /// </summary>
    private sealed class EvictionProbe : IDisposable
    {
        /// <summary>
        /// 指标测量监听
        /// </summary>
        private readonly MeterListener _listener = new();

        /// <summary>
        /// 采集到的测量记录
        /// </summary>
        private readonly List<(string? Stream, string? Ring)> _measurements = new();

        /// <summary>
        /// 订阅事件缓冲逐出计数器
        /// </summary>
        public EvictionProbe()
        {
            _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            {
                string? stream = null;
                string? ring = null;
                foreach (var tag in tags)
                {
                    if (tag.Key == "stream")
                    {
                        stream = tag.Value?.ToString();
                    }
                    else if (tag.Key == "ring")
                    {
                        ring = tag.Value?.ToString();
                    }
                }

                lock (_measurements)
                {
                    for (var index = 0; index < value; index++)
                    {
                        _measurements.Add((stream, ring));
                    }
                }
            });
            _listener.EnableMeasurementEvents(FurionMetrics.BufferEvicted);
            _listener.Start();
        }

        /// <summary>
        /// 统计指定来源标签的逐出次数
        /// </summary>
        /// <param name="stream">来源流标签</param>
        /// <param name="ring">来源环标签</param>
        /// <returns>逐出次数</returns>
        public long Count(string stream, string ring)
        {
            lock (_measurements)
            {
                return _measurements.Count(entry => entry.Stream == stream && entry.Ring == ring);
            }
        }

        /// <inheritdoc />
        public void Dispose() => _listener.Dispose();
    }
}
