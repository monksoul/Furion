// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 发现记录的内存存储
/// </summary>
/// <remarks>
/// 单个插件记录超过上限时淘汰最旧的记录。
/// 全局记录超过上限后不再接收新插件的记录。
/// 可以并发调用。
/// </remarks>
internal sealed class FurionDiscoveryStore : IFurionDiscoveryStore
{
    /// <summary>
    /// 观测选项
    /// </summary>
    private readonly FurionDiscoveryOptions _options;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 分桶同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 按归属插件分桶的发现记录
    /// </summary>
    private readonly Dictionary<string, FurionDiscoveryBucket> _buckets = new(StringComparer.Ordinal);

    /// <summary>
    /// 全局记录总数
    /// </summary>
    private int _total;

    /// <summary>
    /// 初始化自动发现观测存储
    /// </summary>
    /// <param name="options">观测选项</param>
    /// <param name="timeProvider">时钟，默认空时用系统时钟</param>
    /// <exception cref="ArgumentNullException">观测选项为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">选项上界非正数时抛出</exception>
    public FurionDiscoveryStore(FurionDiscoveryOptions options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 全局记录总数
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

    /// <inheritdoc />
    /// <remarks>
    /// 超过全局上限后不再接收新插件的记录，不淘汰其他插件的数据。
    /// </remarks>
    /// <exception cref="ArgumentNullException">发现记录或记录上的插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">记录上的插件标识为空或只含空白时抛出</exception>
    public Task WriteAsync(FurionDiscoveryRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.PluginId);
        cancellationToken.ThrowIfCancellationRequested();
        if (!_options.DiscoveryEnabled)
        {
            return Task.CompletedTask;
        }

        lock (_sync)
        {
            if (!_buckets.TryGetValue(record.PluginId, out var bucket))
            {
                if (_total >= _options.GlobalRecordLimit)
                {
                    return Task.CompletedTask;
                }

                bucket = new FurionDiscoveryBucket();
                _buckets[record.PluginId] = bucket;
            }
            else if (bucket.Records.Count >= _options.PerPluginRecordLimit || _total >= _options.GlobalRecordLimit)
            {
                if (bucket.Records.Count == 0)
                {
                    return Task.CompletedTask;
                }

                var evicted = bucket.Records[0];
                bucket.Records.RemoveAt(0);
                bucket.Subtract(evicted.Status);
                _total--;
            }

            bucket.Records.Add(record);
            bucket.Add(record.Status);
            _total++;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 按过滤条件读取发现记录，结果受上限约束
    /// </summary>
    /// <param name="query">过滤条件与查询上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最近写入在前的记录清单</returns>
    /// <exception cref="ArgumentNullException">查询条件为空时抛出</exception>
    public ValueTask<IReadOnlyList<FurionDiscoveryRecord>> QueryAsync(FurionDiscoveryQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            var results = new List<FurionDiscoveryRecord>();
            foreach (var (owner, bucket) in _buckets)
            {
                if (query.PluginId is not null && !string.Equals(owner, query.PluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var record in bucket.Records)
                {
                    if (Matches(record, query))
                    {
                        results.Add(record);
                    }
                }
            }

            if (results.Count == 0)
            {
                return ValueTask.FromResult<IReadOnlyList<FurionDiscoveryRecord>>([]);
            }

            results.Sort(static (left, right) => right.TimestampUtc.CompareTo(left.TimestampUtc));
            var limit = Math.Min(query.Limit, _options.QueryResultLimit);
            return ValueTask.FromResult<IReadOnlyList<FurionDiscoveryRecord>>(results.Count > limit
                ? results.GetRange(0, limit)
                : results);
        }
    }

    /// <summary>
    /// 汇总发现记录状态
    /// </summary>
    /// <param name="pluginId">归属插件标识，空表示全部插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>状态计数与汇总时刻</returns>
    public ValueTask<FurionDiscoverySummary> SummarizeAsync(string? pluginId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            var total = 0;
            var active = 0;
            var superseded = 0;
            var failed = 0;
            foreach (var (owner, bucket) in _buckets)
            {
                if (pluginId is not null && !string.Equals(owner, pluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                total += bucket.Total;
                active += bucket.Active;
                superseded += bucket.Superseded;
                failed += bucket.Failed;
            }

            return ValueTask.FromResult(new FurionDiscoverySummary(total, active, superseded, failed,
                _timeProvider.GetUtcNow()));
        }
    }

    /// <inheritdoc />
    public Task SupersedeAsync(string pluginId, string contractTypeName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Supersede(pluginId, contractTypeName, null);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 把目标契约指定时刻前的生效记录转为被覆盖
    /// </summary>
    /// <remarks>
    /// 只更新旧记录，新写入的记录保持生效。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contractTypeName">目标契约类型全名</param>
    /// <param name="notAfter">只覆盖不晚于这个时刻的记录，默认空表示全部</param>
    /// <exception cref="ArgumentNullException">插件标识或契约类型全名为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或契约类型全名为空或只含空白时抛出</exception>
    internal void Supersede(string pluginId, string contractTypeName, DateTimeOffset? notAfter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(contractTypeName);
        lock (_sync)
        {
            if (_buckets.TryGetValue(pluginId, out var bucket))
            {
                bucket.Supersede(contractTypeName, notAfter);
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public Task RemoveAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_buckets.Remove(pluginId, out var bucket))
            {
                _total -= bucket.Total;
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 判断记录是否命中过滤
    /// </summary>
    /// <param name="record">发现记录</param>
    /// <param name="query">查询过滤</param>
    /// <returns>是否命中</returns>
    private static bool Matches(FurionDiscoveryRecord record, FurionDiscoveryQuery query)
    {
        if (!Same(query.PluginId, record.PluginId))
        {
            return false;
        }

        if (!Same(query.Family, record.Family))
        {
            return false;
        }

        if (!Same(query.AssemblyName, record.SourceAssembly))
        {
            return false;
        }

        return Same(query.TypeName, record.ImplementationTypeName) && Same(query.IsActive, record.Status);
    }

    /// <summary>
    /// 判断文本过滤是否命中
    /// </summary>
    /// <param name="filter">过滤值，空表示不过滤</param>
    /// <param name="value">记录值</param>
    /// <returns>是否命中</returns>
    private static bool Same(string? filter, string value) =>
        filter is null || string.Equals(filter, value, StringComparison.Ordinal);

    /// <summary>
    /// 判断生效过滤是否命中
    /// </summary>
    /// <param name="filter">过滤值，空表示不过滤</param>
    /// <param name="status">记录状态</param>
    /// <returns>是否命中</returns>
    private static bool Same(bool? filter, FurionDiscoveryStatus status) =>
        filter is null || (status is FurionDiscoveryStatus.Active) == filter.Value;

    /// <summary>
    /// 单个插件的发现记录桶
    /// </summary>
    /// <remarks>
    /// 保存这个插件的全部发现记录。
    /// 只在自动发现观测存储的锁内使用。
    /// </remarks>
    private sealed class FurionDiscoveryBucket
    {
        /// <summary>
        /// 记录清单，默认空
        /// </summary>
        public List<FurionDiscoveryRecord> Records { get; } = [];

        /// <summary>
        /// 记录总数
        /// </summary>
        public int Total { get; private set; }

        /// <summary>
        /// 按状态计数的下标表
        /// </summary>
        private readonly int[] _counts = new int[4];

        /// <summary>
        /// 生效条数
        /// </summary>
        public int Active => _counts[(int)FurionDiscoveryStatus.Active];

        /// <summary>
        /// 被覆盖条数
        /// </summary>
        public int Superseded => _counts[(int)FurionDiscoveryStatus.Superseded];

        /// <summary>
        /// 失败条数
        /// </summary>
        public int Failed => _counts[(int)FurionDiscoveryStatus.Failed];

        /// <summary>
        /// 把目标契约上的生效记录转为被覆盖
        /// </summary>
        /// <remarks>
        /// 旧记录只更新状态，不删除。
        /// </remarks>
        /// <param name="contractTypeName">目标契约类型全名</param>
        /// <param name="notAfter">只覆盖不晚于这个时刻的记录，默认空表示全部</param>
        public void Supersede(string contractTypeName, DateTimeOffset? notAfter = null)
        {
            for (var index = 0; index < Records.Count; index++)
            {
                var record = Records[index];
                if (record.Status is FurionDiscoveryStatus.Active &&
                    string.Equals(record.ContractTypeName, contractTypeName, StringComparison.Ordinal) &&
                    (notAfter is null || record.TimestampUtc <= notAfter))
                {
                    Records[index] = record with { Status = FurionDiscoveryStatus.Superseded };
                    _counts[(int)FurionDiscoveryStatus.Active]--;
                    _counts[(int)FurionDiscoveryStatus.Superseded]++;
                }
            }
        }

        /// <summary>
        /// 计入一条记录
        /// </summary>
        /// <param name="status">记录状态</param>
        public void Add(FurionDiscoveryStatus status)
        {
            Total++;
            _counts[(int)status]++;
        }

        /// <summary>
        /// 扣减一条记录
        /// </summary>
        /// <param name="status">记录状态</param>
        public void Subtract(FurionDiscoveryStatus status)
        {
            Total--;
            _counts[(int)status]--;
        }
    }
}
