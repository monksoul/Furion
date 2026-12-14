// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Samples.RequestMonitor;

/// <summary>
/// 请求观测的有界内存存储
/// </summary>
/// <remarks>
/// 记录只含字符串、数字与时间。
/// 最近请求按条数上限覆盖最旧一条。
/// 读写线程安全。
/// </remarks>
public sealed class RequestTrafficStore
{
    /// <summary>
    /// 共享存储
    /// </summary>
    public static RequestTrafficStore Shared { get; } = new();

    /// <summary>
    /// 最近请求保留条数，500
    /// </summary>
    public const int RecentCapacity = 500;

    /// <summary>
    /// 慢请求阈值毫秒，500
    /// </summary>
    public const double SlowThresholdMilliseconds = 500;

    /// <summary>
    /// 读写同步锁
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 最近请求，最旧在前
    /// </summary>
    private readonly Queue<RequestObservation> _recent = new();

    /// <summary>
    /// 按 HTTP 方法计数
    /// </summary>
    private readonly Dictionary<string, int> _byMethod = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 按状态码类别计数
    /// </summary>
    private readonly Dictionary<int, int> _byStatusClass = [];

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 请求总数
    /// </summary>
    private long _total;

    /// <summary>
    /// 慢请求数
    /// </summary>
    private long _slow;

    /// <summary>
    /// 初始化请求观测存储
    /// </summary>
    /// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
    public RequestTrafficStore(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 记录一次请求
    /// </summary>
    /// <param name="method">HTTP 方法</param>
    /// <param name="path">请求路径</param>
    /// <param name="statusCode">响应状态码，取不到时为空</param>
    /// <param name="durationMilliseconds">请求耗时毫秒</param>
    /// <exception cref="ArgumentNullException">方法或路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">方法或路径为空或只含空白时抛出</exception>
    public void Add(string method, string path, int? statusCode, double durationMilliseconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var observation = new RequestObservation(_timeProvider.GetUtcNow(), method, path, statusCode, durationMilliseconds);
        var statusClass = statusCode is { } code ? code / 100 : 0;
        lock (_gate)
        {
            _total++;
            if (durationMilliseconds >= SlowThresholdMilliseconds)
            {
                _slow++;
            }

            _byMethod[method] = _byMethod.GetValueOrDefault(method) + 1;
            _byStatusClass[statusClass] = _byStatusClass.GetValueOrDefault(statusClass) + 1;
            _recent.Enqueue(observation);
            while (_recent.Count > RecentCapacity)
            {
                _recent.Dequeue();
            }
        }
    }

    /// <summary>
    /// 读取最近请求
    /// </summary>
    /// <param name="limit">返回条数，超过保留条数时按保留条数返回</param>
    /// <returns>最新在前的请求记录</returns>
    public IReadOnlyList<RequestObservation> Recent(int limit)
    {
        limit = Math.Clamp(limit, 0, RecentCapacity);
        lock (_gate)
        {
            return limit == 0 ? [] : [.. _recent.Reverse().Take(limit)];
        }
    }

    /// <summary>
    /// 读取计数快照
    /// </summary>
    /// <param name="recentLimit">快照里携带的最近请求条数</param>
    /// <returns>计数快照</returns>
    public RequestTrafficSnapshot Snapshot(int recentLimit)
    {
        recentLimit = Math.Clamp(recentLimit, 0, RecentCapacity);
        lock (_gate)
        {
            return new RequestTrafficSnapshot(
                _total,
                _slow,
                new Dictionary<string, int>(_byMethod, StringComparer.OrdinalIgnoreCase),
                _byStatusClass.ToDictionary(static pair => DescribeStatusClass(pair.Key), static pair => pair.Value),
                recentLimit == 0 ? [] : [.. _recent.Reverse().Take(recentLimit)]);
        }
    }

    /// <summary>
    /// 清空全部记录与计数
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _recent.Clear();
            _byMethod.Clear();
            _byStatusClass.Clear();
            _total = 0;
            _slow = 0;
        }
    }

    /// <summary>
    /// 描述状态码类别
    /// </summary>
    /// <param name="statusClass">状态码类别</param>
    /// <returns>类别文本，取不到状态码时为 unknown</returns>
    private static string DescribeStatusClass(int statusClass) => statusClass switch
    {
        0 => "unknown",
        2 => "2xx",
        3 => "3xx",
        4 => "4xx",
        5 => "5xx",
        _ => statusClass + "xx"
    };
}
