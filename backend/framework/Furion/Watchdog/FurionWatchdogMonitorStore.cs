// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Watchdog;

/// <summary>
/// 看门狗观测的内存默认存储
/// </summary>
/// <remarks>
/// 单插件或全局计数满上限时丢弃最旧的一条。
/// 记录不持有任务与取消源。
/// </remarks>
internal sealed class FurionWatchdogMonitorStore : IFurionWatchdogMonitorStore
{
    /// <summary>
    /// 观测选项
    /// </summary>
    private readonly FurionWatchdogOptions _options;

    /// <summary>
    /// 同步锁，保护超时记录、计数与守卫清理
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 按归属插件分桶的超时记录
    /// </summary>
    private readonly Dictionary<string, List<FurionWatchdogTimeoutRecord>> _buckets = new(StringComparer.Ordinal);

    /// <summary>
    /// 监控守卫登记表
    /// </summary>
    private readonly ConcurrentDictionary<string, FurionWatchdogGuardRecord> _guards = new(StringComparer.Ordinal);

    /// <summary>
    /// 执行中守卫数量
    /// </summary>
    private int _activeGuards;

    /// <summary>
    /// 全局超时记录总数
    /// </summary>
    private int _total;

    /// <summary>
    /// 被逐出的超时记录累计数
    /// </summary>
    private long _evictedTimeouts;

    /// <summary>
    /// 执行中守卫登记序号
    /// </summary>
    private int _guardSequence;

    /// <summary>
    /// 初始化看门狗观测存储
    /// </summary>
    /// <param name="options">观测选项</param>
    /// <exception cref="ArgumentNullException">观测选项为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">选项上界非正数时抛出</exception>
    public FurionWatchdogMonitorStore(FurionWatchdogOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
    }

    /// <summary>
    /// 全局超时记录总数
    /// </summary>
    internal int Total
    {
        get
        {
            lock (_sync)
            {
                return _total;
            }
        }
    }

    /// <summary>
    /// 被逐出的超时记录累计数
    /// </summary>
    /// <remarks>
    /// 单分组与全局逐出都计入。
    /// </remarks>
    internal long EvictedTimeouts
    {
        get
        {
            lock (_sync)
            {
                return _evictedTimeouts;
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">记录为空或插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">记录里的插件标识为空或只含空白时抛出</exception>
    public void RecordTimeout(FurionWatchdogTimeoutRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.PluginId);
        if (!_options.Enabled)
        {
            return;
        }

        lock (_sync)
        {
            while (_total >= _options.GlobalRecordLimit)
            {
                if (EvictOldestAcrossBuckets())
                {
                    continue;
                }

                _buckets.Clear();
                _total = 0;
                break;
            }

            if (!_buckets.TryGetValue(record.PluginId, out var records))
            {
                records = [];
                _buckets[record.PluginId] = records;
            }
            else if (records.Count >= _options.PerPluginRecordLimit)
            {
                records.RemoveAt(0);
                _total--;
                MarkEvicted();
            }

            records.Add(record);
            _total++;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// 结果按登记时刻倒序，截断保留最新的记录。
    /// </remarks>
    /// <exception cref="ArgumentNullException">查询过滤条件为空时抛出</exception>
    public IReadOnlyList<FurionWatchdogTimeoutRecord> QueryTimeouts(FurionWatchdogTimeoutQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        List<FurionWatchdogTimeoutRecord> results;
        lock (_sync)
        {
            results = [];
            foreach (var (owner, records) in _buckets)
            {
                if (query.PluginId is not null && !string.Equals(owner, query.PluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var record in records)
                {
                    if (Matches(record, query))
                    {
                        results.Add(record);
                    }
                }
            }
        }

        if (results.Count == 0)
        {
            return [];
        }

        results.Sort(static (left, right) => right.TimestampUtc.CompareTo(left.TimestampUtc));
        var limit = Math.Min(query.Limit, _options.QueryResultLimit);
        return results.Count > limit ? results.GetRange(0, limit) : results;
    }

    /// <inheritdoc />
    public int CountTimeouts() => Total;

    /// <inheritdoc />
    /// <remarks>
    /// 同插件同范围的并发请求各占一槽。
    /// </remarks>
    /// <exception cref="ArgumentNullException">记录为空或插件标识、范围为空时抛出</exception>
    /// <exception cref="ArgumentException">记录里的插件标识或范围为空或只含空白时抛出</exception>
    public string? RegisterGuard(FurionWatchdogGuardRecord guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentException.ThrowIfNullOrWhiteSpace(guard.PluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(guard.Scope);
        if (!_options.Enabled)
        {
            return null;
        }

        if (!ReserveGuardSlot())
        {
            return null;
        }

        var sequence = Interlocked.Increment(ref _guardSequence);
        var key = GuardToken(sequence);
        if (!_guards.TryAdd(key, guard))
        {
            ReleaseGuardSlot();
            return null;
        }

        return key;
    }

    /// <inheritdoc />
    public void CompleteGuard(string? guardToken)
    {
        if (string.IsNullOrEmpty(guardToken))
        {
            return;
        }

        if (_guards.TryRemove(guardToken, out _))
        {
            ReleaseGuardSlot();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionWatchdogGuardRecord> GetGuards(string? pluginId)
    {
        return [.. _guards.Values.Where(guard => pluginId is null || string.Equals(guard.PluginId, pluginId, StringComparison.Ordinal)).OrderBy(static guard => guard.StartedAtUtc)];
    }

    /// <summary>
    /// 预留守卫槽位
    /// </summary>
    /// <returns>仍有槽位返回真</returns>
    private bool ReserveGuardSlot()
    {
        while (true)
        {
            var current = Volatile.Read(ref _activeGuards);
            if (current >= _options.ActiveGuardLimit)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _activeGuards, current + 1, current) == current)
            {
                return true;
            }
        }
    }

    /// <summary>
    /// 归还守卫槽位
    /// </summary>
    private void ReleaseGuardSlot() => Interlocked.Decrement(ref _activeGuards);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Remove(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            if (_buckets.Remove(pluginId, out var records))
            {
                _total -= records.Count;
            }

            foreach (var (key, guard) in _guards)
            {
                if (string.Equals(guard.PluginId, pluginId, StringComparison.Ordinal) && _guards.TryRemove(key, out _))
                {
                    ReleaseGuardSlot();
                }
            }
        }
    }

    /// <summary>
    /// 判断文本过滤是否命中
    /// </summary>
    /// <param name="filter">过滤值，为空表示不过滤</param>
    /// <param name="value">记录值</param>
    /// <returns>是否命中</returns>
    private static bool Same(string? filter, string value) => filter is null || string.Equals(filter, value, StringComparison.Ordinal);

    /// <summary>
    /// 判断记录是否命中过滤
    /// </summary>
    /// <param name="record">超时记录</param>
    /// <param name="query">查询过滤</param>
    /// <returns>是否命中</returns>
    private static bool Matches(FurionWatchdogTimeoutRecord record, FurionWatchdogTimeoutQuery query)
    {
        if (!Same(query.PluginId, record.PluginId))
        {
            return false;
        }

        if (!Same(query.Phase, record.Phase))
        {
            return false;
        }

        return query.SinceUtc is null || record.TimestampUtc >= query.SinceUtc.Value;
    }

    /// <summary>
    /// 全局逐出跨分组最旧的一条超时记录
    /// </summary>
    /// <returns>逐出一条返回真，无可逐出记录返回假</returns>
    private bool EvictOldestAcrossBuckets()
    {
        string? oldestPlugin = null;
        List<FurionWatchdogTimeoutRecord>? oldestBucket = null;
        foreach (var (pluginId, records) in _buckets)
        {
            if (records.Count == 0)
            {
                continue;
            }

            if (oldestBucket is null || records[0].TimestampUtc < oldestBucket[0].TimestampUtc)
            {
                oldestPlugin = pluginId;
                oldestBucket = records;
            }
        }

        if (oldestBucket is null)
        {
            return false;
        }

        oldestBucket.RemoveAt(0);
        _total--;
        MarkEvicted();
        if (oldestBucket.Count == 0)
        {
            _buckets.Remove(oldestPlugin!);
        }

        return true;
    }

    /// <summary>
    /// 登记一条超时记录的逐出
    /// </summary>
    private void MarkEvicted()
    {
        _evictedTimeouts++;
        FurionMetrics.WatchdogTimeoutsEvicted.Add(1);
    }

    /// <summary>
    /// 计算守卫登记令牌
    /// </summary>
    /// <param name="sequence">请求唯一序号</param>
    /// <returns>不透明令牌</returns>
    private static string GuardToken(int sequence) => sequence.ToString(CultureInfo.InvariantCulture);
}
