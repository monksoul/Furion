// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Threading.RateLimiting;

namespace Furion.Hosting.RateLimiting;

/// <summary>
/// 按客户端 IP 计数的固定窗口限流器
/// </summary>
internal sealed class FurionIpRateLimiter : RateLimiter
{
    /// <summary>
    /// 默认跟踪客户端数量上界
    /// </summary>
    internal const int DefaultMaxTrackedClients = 100_000;

    /// <summary>
    /// 默认单次清理最多淘汰的未过期客户端条数
    /// </summary>
    internal const int DefaultSweepBudget = 1024;

    /// <summary>
    /// 缺少客户端地址时使用的占位地址
    /// </summary>
    private static readonly IPAddress s_unknownAddress = IPAddress.None;

    /// <summary>
    /// 客户端计数表
    /// </summary>
    private readonly ConcurrentDictionary<IPAddress, Counter> _counters = new();

    /// <summary>
    /// 单窗口允许的请求数
    /// </summary>
    private readonly int _permitLimit;

    /// <summary>
    /// 窗口时长
    /// </summary>
    private readonly TimeSpan _window;

    /// <summary>
    /// 窗口时长刻度
    /// </summary>
    private readonly long _windowTicks;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// HTTP 上下文访问器
    /// </summary>
    private readonly IHttpContextAccessor _accessor;

    /// <summary>
    /// 跟踪客户端数量上界
    /// </summary>
    private readonly int _maxTrackedClients;

    /// <summary>
    /// 单次清理最多淘汰的未过期客户端条数
    /// </summary>
    private readonly int _sweepBudget;

    /// <summary>
    /// 达到上界后新客户端共用的溢出计数桶
    /// </summary>
    private readonly Counter _overflowCounter = new();

    /// <summary>
    /// 清理同步锁
    /// </summary>
    private readonly Lock _evictionSync = new();

    /// <summary>
    /// 跟踪的客户端数量
    /// </summary>
    private int _trackedCount;

    /// <summary>
    /// 上一次清理的时刻刻度
    /// </summary>
    private long _lastSweepTicks;

    /// <summary>
    /// 已执行的清理次数
    /// </summary>
    private int _sweepCount;

    /// <summary>
    /// 清理中标记
    /// </summary>
    private int _sweepInProgress;

    /// <summary>
    /// 最近一次清理的整表遍历次数
    /// </summary>
    private int _lastSweepScanPasses;

    /// <summary>
    /// 最近一次清理删除的客户端条数
    /// </summary>
    private int _lastSweepRemovedCount;

    /// <summary>
    /// 初始化限流器
    /// </summary>
    /// <param name="permitLimit">单窗口允许的请求数</param>
    /// <param name="window">窗口时长</param>
    /// <param name="accessor">HTTP 上下文访问器</param>
    /// <param name="timeProvider">时钟，空时使用系统时钟</param>
    /// <param name="maxTrackedClients">跟踪客户端数量上界，默认 100000</param>
    /// <param name="sweepBudget">单次清理最多淘汰的未过期客户端条数，默认 1024</param>
    /// <exception cref="ArgumentNullException">上下文访问器为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">请求数、窗口、上界或清理预算不是正数时抛出</exception>
    public FurionIpRateLimiter(int permitLimit, TimeSpan window, IHttpContextAccessor accessor, TimeProvider? timeProvider = null, int maxTrackedClients = DefaultMaxTrackedClients, int sweepBudget = DefaultSweepBudget)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentOutOfRangeException.ThrowIfLessThan(permitLimit, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTrackedClients, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(sweepBudget, 1);
        _permitLimit = permitLimit;
        _window = window;
        _windowTicks = window.Ticks;
        _accessor = accessor;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _maxTrackedClients = maxTrackedClients;
        _sweepBudget = sweepBudget;
    }

    /// <summary>
    /// 当前跟踪的客户端数量
    /// </summary>
    internal int TrackedClientCount => _counters.Count;

    /// <summary>
    /// 已执行的清理次数
    /// </summary>
    internal int SweepCount => Volatile.Read(ref _sweepCount);

    /// <summary>
    /// 最近一次清理的整表遍历次数
    /// </summary>
    internal int LastSweepScanPasses => Volatile.Read(ref _lastSweepScanPasses);

    /// <summary>
    /// 最近一次清理删除的客户端条数
    /// </summary>
    internal int LastSweepRemovedCount => Volatile.Read(ref _lastSweepRemovedCount);

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">请求数小于 1 时抛出</exception>
    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(permitCount, 1);
        var now = _timeProvider.GetUtcNow();
        var address = _accessor.HttpContext?.Connection.RemoteIpAddress ?? s_unknownAddress;
        var counter = _counters.TryGetValue(address, out var tracked)
            ? tracked
            : ResolveUntrackedCounter(address, now.UtcTicks);

        bool acquired;
        TimeSpan retryAfter;
        lock (counter.Sync)
        {
            var elapsedTicks = now.UtcTicks - counter.WindowStartTicks;
            if (counter.WindowStartTicks == 0 || elapsedTicks >= _windowTicks)
            {
                counter.WindowStartTicks = now.UtcTicks;
                counter.Count = 0;
                elapsedTicks = 0;
            }

            Volatile.Write(ref counter.LastSeenTicks, now.UtcTicks);
            if (permitCount <= _permitLimit - counter.Count)
            {
                counter.Count += permitCount;
                acquired = true;
                retryAfter = TimeSpan.Zero;
            }
            else
            {
                acquired = false;
                retryAfter = TimeSpan.FromTicks(Math.Max(0, _windowTicks - elapsedTicks));
            }
        }

        Maintain(now.UtcTicks);

        return acquired ? AcquiredLease.Instance : new RejectedLease(retryAfter);
    }

    /// <inheritdoc />
    public override TimeSpan? IdleDuration => null;

    /// <inheritdoc />
    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<RateLimitLease>(AttemptAcquireCore(permitCount));
    }

    /// <inheritdoc />
    public override RateLimiterStatistics? GetStatistics() => null;

    /// <summary>
    /// 解析未跟踪地址使用的计数桶
    /// </summary>
    /// <param name="address">客户端地址</param>
    /// <param name="nowTicks">当前 UTC 刻度</param>
    /// <returns>地址自己的计数桶或共享的溢出计数桶</returns>
    private Counter ResolveUntrackedCounter(IPAddress address, long nowTicks)
    {
        if (Volatile.Read(ref _trackedCount) >= _maxTrackedClients)
        {
            return _overflowCounter;
        }

        var created = new Counter { LastSeenTicks = nowTicks };
        if (_counters.TryAdd(address, created))
        {
            Interlocked.Increment(ref _trackedCount);
            return created;
        }

        return _counters.GetValueOrDefault(address, _overflowCounter);
    }

    /// <summary>
    /// 按窗口节奏触发清理
    /// </summary>
    /// <param name="nowTicks">当前 UTC 刻度</param>
    private void Maintain(long nowTicks)
    {
        if (nowTicks - Volatile.Read(ref _lastSweepTicks) < _windowTicks)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _sweepInProgress, 1, 0) != 0)
        {
            return;
        }

        try
        {
            Sweep(nowTicks);
        }
        finally
        {
            Volatile.Write(ref _sweepInProgress, 0);
        }
    }

    /// <summary>
    /// 清理过期客户端并淘汰最久未出现的客户端
    /// </summary>
    /// <param name="nowTicks">当前 UTC 刻度</param>
    private void Sweep(long nowTicks) => SweepToCapacity(nowTicks, _maxTrackedClients);

    /// <summary>
    /// 按目标数量清理过期与窗口已结束的客户端
    /// </summary>
    /// <param name="nowTicks">当前 UTC 刻度</param>
    /// <param name="targetCount">清理后允许保留的客户端数量</param>
    /// <returns>本次实际删除的客户端条数</returns>
    internal int SweepToCapacity(long nowTicks, int targetCount)
    {
        lock (_evictionSync)
        {
            Volatile.Write(ref _lastSweepTicks, nowTicks);
            Interlocked.Increment(ref _sweepCount);
            var expiryTicks = nowTicks - (_windowTicks * 2);
            var evictableTicks = nowTicks - _windowTicks;
            var needed = Math.Max(0, _counters.Count - targetCount);
            var candidateLimit = Math.Min(needed, _sweepBudget);
            var expired = new List<IPAddress>();
            var candidates = new PriorityQueue<IPAddress, long>();
            foreach (var pair in _counters)
            {
                var seenTicks = Volatile.Read(ref pair.Value.LastSeenTicks);
                if (seenTicks < expiryTicks)
                {
                    expired.Add(pair.Key);
                    continue;
                }

                if (candidateLimit == 0 || seenTicks > evictableTicks)
                {
                    continue;
                }

                if (candidates.Count < candidateLimit)
                {
                    candidates.Enqueue(pair.Key, -seenTicks);
                }
                else if (candidates.TryPeek(out _, out var newestKeptTicks) && -seenTicks > newestKeptTicks)
                {
                    candidates.Dequeue();
                    candidates.Enqueue(pair.Key, -seenTicks);
                }
            }

            var removed = 0;
            foreach (var key in expired)
            {
                if (!_counters.TryRemove(key, out _))
                {
                    continue;
                }

                removed++;
                Interlocked.Decrement(ref _trackedCount);
            }

            var evictLimit = Math.Min(_sweepBudget, Math.Max(0, _counters.Count - targetCount));
            while (evictLimit > 0 && candidates.TryDequeue(out var key, out _))
            {
                evictLimit--;
                if (!_counters.TryRemove(key, out _))
                {
                    continue;
                }

                removed++;
                Interlocked.Decrement(ref _trackedCount);
            }

            Volatile.Write(ref _lastSweepRemovedCount, removed);
            Volatile.Write(ref _lastSweepScanPasses, 1);
            return removed;
        }
    }

    /// <summary>
    /// 客户端或溢出桶的计数状态
    /// </summary>
    private sealed class Counter
    {
        /// <summary>
        /// 计数同步锁
        /// </summary>
        public Lock Sync { get; } = new();

        /// <summary>
        /// 当前窗口起点 UTC 刻度
        /// </summary>
        public long WindowStartTicks;

        /// <summary>
        /// 当前窗口已用请求数
        /// </summary>
        public int Count;

        /// <summary>
        /// 最近一次出现的 UTC 刻度
        /// </summary>
        public long LastSeenTicks;
    }

    /// <summary>
    /// 放行租约
    /// </summary>
    private sealed class AcquiredLease : RateLimitLease
    {
        /// <summary>
        /// 共享实例
        /// </summary>
        public static readonly AcquiredLease Instance = new();

        /// <inheritdoc />
        public override bool IsAcquired => true;

        /// <inheritdoc />
        public override IEnumerable<string> MetadataNames => [];

        /// <inheritdoc />
        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = null;
            return false;
        }
    }

    /// <summary>
    /// 拒绝租约
    /// </summary>
    /// <param name="retryAfter">建议重试等待时长</param>
    private sealed class RejectedLease(TimeSpan retryAfter) : RateLimitLease
    {
        /// <inheritdoc />
        public override bool IsAcquired => false;

        /// <inheritdoc />
        public override IEnumerable<string> MetadataNames => [MetadataName.RetryAfter.Name];

        /// <inheritdoc />
        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (string.Equals(metadataName, MetadataName.RetryAfter.Name, StringComparison.Ordinal))
            {
                metadata = retryAfter;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}
