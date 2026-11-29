// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Events;

/// <summary>
/// 保留最近事件的内存环形缓冲
/// </summary>
/// <remarks>
/// 缓冲跨插件保留，插件卸载时不清除，<see cref="LogLevel.Warning" /> 及以上级别的事件不会被普通事件挤出。
/// 关闭采集后不追加新记录，已有记录仍可查询，单次查询最多返回 500 条。
/// 负载 JSON 超过 4 KB 会截断，截断结果可能不是合法 JSON。
/// </remarks>
internal sealed class FurionEventBuffer : IFurionEventBuffer
{
    /// <summary>
    /// 事件负载 JSON 上限字节数
    /// </summary>
    private const int MaxDataBytes = 4 * 1024;

    /// <summary>
    /// 关键事件缓冲的固定上限
    /// </summary>
    private const int CriticalCap = 1000;

    /// <summary>
    /// 单次查询返回条数硬上限
    /// </summary>
    private const int MaxPageSize = 500;

    /// <summary>
    /// 关键事件环形缓冲
    /// </summary>
    private readonly FurionBoundedRing<Entry> _critical;

    /// <summary>
    /// 普通事件环形缓冲
    /// </summary>
    private readonly FurionBoundedRing<Entry> _normal;

    /// <summary>
    /// 追加序列，越大越新
    /// </summary>
    private long _sequence;

    /// <summary>
    /// 初始化事件缓冲
    /// </summary>
    /// <remarks>
    /// 关键事件最多 1000 条，其余归普通事件。
    /// </remarks>
    /// <param name="maxSize">事件总条数上限，默认 10000 条</param>
    /// <param name="eviction">逐出观测器，空时不记录逐出指标与告警，默认空</param>
    /// <param name="captureEnabled">是否采集新事件，默认真</param>
    /// <exception cref="ArgumentOutOfRangeException">总上限小于 2 时抛出</exception>
    public FurionEventBuffer(int maxSize = 10000, FurionEvictionObserver? eviction = null, bool captureEnabled = true)
    {
        if (maxSize < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSize), "The event buffer max size must be at least 2.");
        }

        CaptureEnabled = captureEnabled;
        var criticalCapacity = Math.Clamp(maxSize - 1, 1, CriticalCap);
        var normalCapacity = maxSize - criticalCapacity;
        _critical = new FurionBoundedRing<Entry>(criticalCapacity,
            eviction is null ? null : eviction.EventCritical);
        _normal = new FurionBoundedRing<Entry>(normalCapacity,
            eviction is null ? null : eviction.EventNormal);
    }

    /// <inheritdoc />
    public bool CaptureEnabled { get; }

    /// <inheritdoc />
    public int Count => _critical.Count + _normal.Count;

    /// <summary>
    /// 追加一条事件记录
    /// </summary>
    /// <remarks>
    /// 线程安全。
    /// </remarks>
    /// <param name="record">事件记录</param>
    /// <exception cref="ArgumentNullException">事件记录为空时抛出</exception>
    internal void Append(FurionEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var entry = new Entry(Interlocked.Increment(ref _sequence), record);
        if (record.Level >= LogLevel.Warning)
        {
            _critical.Add(entry);
        }
        else
        {
            _normal.Add(entry);
        }
    }

    /// <inheritdoc />
    public (IReadOnlyList<FurionEventRecord> Items, int Total) Query(string? pluginId, string? eventType,
        LogLevel? level, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var merged = new List<Entry>(Count);
        _critical.CopyTo(merged);
        _normal.CopyTo(merged);

        var matched = new List<Entry>(merged.Count);
        for (var index = merged.Count - 1; index >= 0; index--)
        {
            var entry = merged[index];
            if (Matches(entry.Record, pluginId, eventType, level))
            {
                matched.Add(entry);
            }
        }

        matched.Sort(static (a, b) =>
        {
            var byTime = b.Record.TimestampUtc.CompareTo(a.Record.TimestampUtc);
            return byTime != 0 ? byTime : b.Sequence.CompareTo(a.Sequence);
        });
        var total = matched.Count;

        var skip = (long)(page - 1) * pageSize;
        IReadOnlyList<FurionEventRecord> items = [];
        if (skip < total)
        {
            var take = (int)Math.Min(pageSize, total - skip);
            items = [.. matched.Skip((int)skip).Take(take).Select(static entry => entry.Record)];
        }

        return (items, total);
    }

    /// <summary>
    /// 判断记录是否命中过滤
    /// </summary>
    /// <param name="record">事件记录</param>
    /// <param name="pluginId">插件标识过滤</param>
    /// <param name="eventType">事件类型过滤</param>
    /// <param name="level">级别过滤</param>
    /// <returns>命中时返回真</returns>
    private static bool Matches(FurionEventRecord record, string? pluginId, string? eventType, LogLevel? level)
    {
        if (pluginId is not null
            && !string.Equals(record.PluginId, pluginId, StringComparison.Ordinal)
            && !string.Equals(record.TargetPluginId, pluginId, StringComparison.Ordinal))
        {
            return false;
        }

        if (eventType is not null && !string.Equals(record.EventType, eventType, StringComparison.Ordinal))
        {
            return false;
        }

        return level is null || record.Level == level;
    }

    /// <summary>
    /// 序列化事件负载为 JSON 字符串
    /// </summary>
    /// <param name="payload">事件负载</param>
    /// <returns>JSON 字符串，空表示无负载或序列化失败</returns>
    internal static string? SerializePayload(object? payload)
    {
        if (payload is null)
        {
            return null;
        }

        var rented = ArrayPool<byte>.Shared.Rent(MaxDataBytes);
        Utf8JsonWriter? json = null;
        PooledBoundedWriter? buffer = null;
        try
        {
            buffer = new PooledBoundedWriter(rented, MaxDataBytes);
            json = new Utf8JsonWriter(buffer);
            try
            {
                JsonSerializer.Serialize(json, payload, payload.GetType(), FurionJsonSerializer.PlatformOptions);
                json.Flush();
            }
            catch (PayloadTooLargeException)
            {
            }
            catch
            {
                return null;
            }

            return buffer.WrittenCount == 0 ? null : Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
        finally
        {
            try
            {
                json?.Dispose();
            }
            catch (PayloadTooLargeException)
            {
            }

            if (buffer is not null)
            {
                rented.AsSpan(0, buffer.WrittenCount).Clear();
            }

            ArrayPool<byte>.Shared.Return(rented, clearArray: buffer is null);
        }
    }

    /// <summary>
    /// 环内条目，携带单调递增的追加序列
    /// </summary>
    /// <param name="Sequence">追加序列，越大越新</param>
    /// <param name="Record">事件记录</param>
    private sealed record Entry(long Sequence, FurionEventRecord Record);

    /// <summary>
    /// 负载序列化超过上限时用的内部异常
    /// </summary>
    private sealed class PayloadTooLargeException : Exception
    {
        /// <summary>
        /// 初始化哨兵异常
        /// </summary>
        public PayloadTooLargeException()
            : base("The serialized event payload exceeded the buffer limit.")
        {
        }
    }

    /// <summary>
    /// 基于池借字节数组的有界写入器
    /// </summary>
    /// <remarks>
    /// 底层数组由 <c>ArrayPool</c> 借出，使用后由调用方归还。
    /// </remarks>
    /// <param name="buffer"><c>ArrayPool</c> 借用的字节数组</param>
    /// <param name="limit">字节上限</param>
    private sealed class PooledBoundedWriter(byte[] buffer, int limit) : IBufferWriter<byte>
    {
        /// <summary>
        /// 字节上限
        /// </summary>
        private readonly int _limit = Math.Min(limit, buffer.Length);

        /// <summary>
        /// 已写入字节数
        /// </summary>
        private int _written;

        /// <summary>
        /// 已写入字节数
        /// </summary>
        public int WrittenCount => _written;

        /// <summary>
        /// 已写入字节
        /// </summary>
        public ReadOnlySpan<byte> WrittenSpan => buffer.AsSpan(0, _written);

        /// <inheritdoc />
        /// <exception cref="ArgumentOutOfRangeException">写入长度为负数时抛出</exception>
        /// <exception cref="PayloadTooLargeException">写入后超过字节上限时抛出</exception>
        public void Advance(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            if (_written + count > _limit)
            {
                throw new PayloadTooLargeException();
            }

            _written += count;
        }

        /// <inheritdoc />
        /// <exception cref="PayloadTooLargeException">剩余上限不足时抛出</exception>
        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            var remaining = Ensure(sizeHint);
            return buffer.AsMemory(_written, remaining);
        }

        /// <inheritdoc />
        /// <exception cref="PayloadTooLargeException">剩余上限不足时抛出</exception>
        public Span<byte> GetSpan(int sizeHint = 0)
        {
            var remaining = Ensure(sizeHint);
            return buffer.AsSpan(_written, remaining);
        }

        /// <summary>
        /// 校验建议写入长度并返回剩余可写字节数
        /// </summary>
        /// <param name="sizeHint">建议写入长度</param>
        /// <returns>剩余可写字节数</returns>
        /// <exception cref="PayloadTooLargeException">剩余上限不足时抛出</exception>
        private int Ensure(int sizeHint)
        {
            var hint = Math.Max(1, sizeHint);
            if (_written + hint > _limit)
            {
                throw new PayloadTooLargeException();
            }

            return _limit - _written;
        }
    }
}
