// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 保存最近日志的内存环形缓冲
/// </summary>
/// <remarks>
/// 保存最近日志，写满后覆盖最旧的一条，默认最多 2000 条。
/// 同一时刻的日志按追加序列排列，查询结果稳定。
/// 追加与查询线程安全。
/// </remarks>
internal sealed class FurionLogBuffer : IFurionLogBuffer
{
    /// <summary>
    /// 异常文本上限字符数
    /// </summary>
    internal static readonly int MaxExceptionChars = FurionDefaults.LogExceptionMaxChars;

    /// <summary>
    /// 日志消息上限字符数
    /// </summary>
    internal static readonly int MaxMessageChars = FurionDefaults.LogMessageMaxChars;

    /// <summary>
    /// 单次查询返回条数硬上限
    /// </summary>
    private const int MaxPageSize = 500;

    /// <summary>
    /// 日志环形缓冲
    /// </summary>
    private readonly FurionBoundedRing<Entry> _ring;

    /// <summary>
    /// 追加序列，越大越新
    /// </summary>
    private long _sequence;

    /// <summary>
    /// 初始化日志缓冲
    /// </summary>
    /// <param name="maxSize">条数上限，默认 2000 条</param>
    /// <param name="eviction">逐出观测器，空时不记录逐出指标与告警，默认空</param>
    /// <exception cref="ArgumentOutOfRangeException">上限小于 1 时抛出</exception>
    public FurionLogBuffer(int maxSize = 2000, FurionEvictionObserver? eviction = null)
    {
        if (maxSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSize), "The log buffer max size must be at least 1.");
        }

        _ring = new FurionBoundedRing<Entry>(maxSize, eviction is null ? null : eviction.LogRing);
    }

    /// <inheritdoc />
    public int Count => _ring.Count;

    /// <summary>
    /// 追加一条日志记录
    /// </summary>
    /// <param name="record">日志记录</param>
    /// <exception cref="ArgumentNullException">日志记录为空时抛出</exception>
    internal void Append(FurionLogRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Message.Length > MaxMessageChars || (record.ExceptionText?.Length ?? 0) > MaxExceptionChars)
        {
            record = new FurionLogRecord(record.LogId, record.TimestampUtc, record.Level,
                TruncateMessage(record.Message), record.Category, TruncateException(record.ExceptionText),
                record.PluginId, record.Properties);
        }

        _ring.Add(new Entry(Interlocked.Increment(ref _sequence), record));
    }

    /// <inheritdoc />
    public (IReadOnlyList<FurionLogRecord> Items, int Total) Query(LogLevel? level, string? category, string? search,
        int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var all = new List<Entry>(_ring.Count);
        _ring.CopyTo(all);

        var hasCategory = !string.IsNullOrEmpty(category);
        var hasSearch = !string.IsNullOrEmpty(search);
        var matched = new List<Entry>(all.Count);
        for (var index = all.Count - 1; index >= 0; index--)
        {
            var entry = all[index];
            if (Matches(entry.Record, level, category, search, hasCategory, hasSearch))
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
        IReadOnlyList<FurionLogRecord> items = [];
        if (skip < total)
        {
            var take = (int)Math.Min(pageSize, total - skip);
            items = [.. matched.Skip((int)skip).Take(take).Select(static entry => entry.Record)];
        }

        return (items, total);
    }

    /// <summary>
    /// 判断日志是否命中过滤
    /// </summary>
    /// <param name="record">日志记录</param>
    /// <param name="level">级别过滤</param>
    /// <param name="category">分类包含过滤</param>
    /// <param name="search">消息或异常搜索</param>
    /// <param name="hasCategory">是否启用分类过滤</param>
    /// <param name="hasSearch">是否启用搜索</param>
    /// <returns>命中时返回真</returns>
    private static bool Matches(FurionLogRecord record, LogLevel? level, string? category, string? search,
        bool hasCategory, bool hasSearch)
    {
        if (level is not null && record.Level != level)
        {
            return false;
        }

        if (hasCategory && !record.Category.Contains(category!, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!hasSearch)
        {
            return true;
        }

        if (record.Message.Contains(search!, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return record.ExceptionText is not null &&
               record.ExceptionText.Contains(search!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 截断异常文本到上限
    /// </summary>
    /// <param name="exception">异常文本</param>
    /// <returns>截断后的异常文本，空表示无</returns>
    internal static string? TruncateException(string? exception)
    {
        if (string.IsNullOrEmpty(exception))
        {
            return null;
        }

        return exception.Length > MaxExceptionChars ? exception[..MaxExceptionChars] : exception;
    }

    /// <summary>
    /// 截断日志消息到上限
    /// </summary>
    /// <param name="message">日志消息</param>
    /// <returns>截断后的日志消息</returns>
    internal static string TruncateMessage(string message) =>
        message.Length > MaxMessageChars ? message[..MaxMessageChars] : message;

    /// <summary>
    /// 环内条目，携带单调递增的追加序列
    /// </summary>
    /// <param name="Sequence">追加序列，越大越新</param>
    /// <param name="Record">日志记录</param>
    private sealed record Entry(long Sequence, FurionLogRecord Record);
}
