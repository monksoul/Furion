// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 请求随机串重放记录的读写面
/// </summary>
internal interface IFurionNonceStore
{
    /// <summary>
    /// 当前仍有记录的分区数
    /// </summary>
    int TrackedPartitionCount { get; }

    /// <summary>
    /// 登记随机串并判定是否重放
    /// </summary>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="windowSeconds">防重放窗口秒数</param>
    /// <param name="partition">分区键，空表示共用一个默认分区</param>
    /// <returns>已用过、分区满或全表满时返回真</returns>
    bool TryConsume(string nonce, int windowSeconds, string? partition = null);
}

/// <summary>
/// 请求随机串重放记录
/// </summary>
/// <remarks>
/// 同一分区内随机串第二次出现即判为重放，记录只存在进程内。
/// 容量按分区键分别封顶，分区写满只拒绝这个分区的新请求。
/// 记录总量也封顶，写满时新请求一律判为重放，直到过期记录被清出。
/// </remarks>
internal sealed class FurionRequestNonceStore : IFurionNonceStore
{
    /// <summary>
    /// 已用随机串与过期时间戳
    /// </summary>
    private readonly ConcurrentDictionary<string, long> _nonces = new();

    /// <summary>
    /// 按登记顺序排列的随机串记录
    /// </summary>
    private readonly ConcurrentQueue<(string Nonce, string Partition, long Expiry)> _order = new();

    /// <summary>
    /// 排出同步锁
    /// </summary>
    private readonly Lock _drainSync = new();

    /// <summary>
    /// 每个分区当前记录数
    /// </summary>
    private readonly ConcurrentDictionary<string, int> _partitionCounts = new(StringComparer.Ordinal);

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 按登记次数计的清扫间隔
    /// </summary>
    private readonly int _cleanupInterval;

    /// <summary>
    /// 记录容量上限
    /// </summary>
    private readonly int _maxEntries;

    /// <summary>
    /// 单个分区的容量上限
    /// </summary>
    private readonly int _maxEntriesPerPartition;

    /// <summary>
    /// 初始化随机串记录
    /// </summary>
    /// <param name="timeProvider">时钟，默认空时使用系统时钟</param>
    /// <param name="options">大脑配置，默认空时使用默认值</param>
    /// <param name="maxEntries">记录容量上限，默认 0 取配置值 200000</param>
    /// <exception cref="ArgumentOutOfRangeException">容量上限不是正数时抛出</exception>
    public FurionRequestNonceStore(TimeProvider? timeProvider = null, FurionOptions? options = null, int maxEntries = 0)
    {
        var security = (options ?? new FurionOptions()).RequestSecurity;
        _maxEntries = maxEntries > 0 ? maxEntries : security.SignatureNonceCapacity;
        ArgumentOutOfRangeException.ThrowIfLessThan(_maxEntries, 1);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _cleanupInterval = Math.Max(1, security.SignatureNonceCleanupInterval);
        _maxEntriesPerPartition = security.SignatureNoncePartitionCapacity > 0
            ? Math.Min(security.SignatureNoncePartitionCapacity, _maxEntries)
            : Math.Max(1, _maxEntries / 4);
    }

    /// <summary>
    /// 登记随机串并判定是否重放
    /// </summary>
    /// <remarks>
    /// 分区写满时只把这个分区的新请求判为重放。
    /// 记录总量写满时新请求一律判为重放，直到过期记录被清出。
    /// </remarks>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="windowSeconds">防重放窗口秒数</param>
    /// <param name="partition">分区键，空表示共用一个默认分区</param>
    /// <returns>已用过、分区满或全表满时返回真</returns>
    /// <exception cref="ArgumentNullException">随机串为空时抛出</exception>
    /// <exception cref="ArgumentException">随机串为空或只含空白时抛出</exception>
    public bool TryConsume(string nonce, int windowSeconds, string? partition = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nonce);
        var bucket = string.IsNullOrEmpty(partition) ? DefaultPartition : partition;
        var nowMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        if (Interlocked.Increment(ref _operations) % _cleanupInterval == 0)
        {
            DrainExpired(nowMs);
        }

        if (_partitionCounts.GetValueOrDefault(bucket) >= _maxEntriesPerPartition)
        {
            DrainExpired(nowMs);
            if (_partitionCounts.GetValueOrDefault(bucket) >= _maxEntriesPerPartition)
            {
                return true;
            }
        }

        if (Volatile.Read(ref _count) >= _maxEntries)
        {
            DrainExpired(nowMs);
            if (Volatile.Read(ref _count) >= _maxEntries)
            {
                return true;
            }
        }

        var expiry = nowMs + (long)windowSeconds * 2000;
        var key = bucket + PartitionSeparator + nonce;
        if (!_nonces.TryAdd(key, expiry))
        {
            return true;
        }

        _order.Enqueue((key, bucket, expiry));
        _partitionCounts.AddOrUpdate(bucket, 1, static (_, current) => current + 1);
        Interlocked.Increment(ref _count);
        return false;
    }

    /// <summary>
    /// 从队首排出过期随机串
    /// </summary>
    /// <remarks>
    /// 同一时刻只允许一个线程排出，未过期的随机串不会被提前清出。
    /// </remarks>
    /// <param name="nowMs">当前毫秒时间戳</param>
    private void DrainExpired(long nowMs)
    {
        lock (_drainSync)
        {
            while (_order.TryPeek(out var head) && head.Expiry <= nowMs)
            {
                if (!_order.TryDequeue(out var entry))
                {
                    continue;
                }

                if (!_nonces.TryRemove(entry.Nonce, out _))
                {
                    continue;
                }

                Interlocked.Decrement(ref _count);
                var remaining = _partitionCounts.AddOrUpdate(entry.Partition, 0,
                    static (_, current) => current > 0 ? current - 1 : 0);
                if (remaining == 0)
                {
                    _partitionCounts.TryRemove(new KeyValuePair<string, int>(entry.Partition, 0));
                }
            }
        }
    }

    /// <summary>
    /// 登记次数
    /// </summary>
    private int _operations;

    /// <summary>
    /// 当前有效记录数
    /// </summary>
    private int _count;

    /// <summary>
    /// 当前仍有记录的分区数
    /// </summary>
    public int TrackedPartitionCount => _partitionCounts.Count;

    /// <summary>
    /// 未给分区键时使用的默认分区名
    /// </summary>
    private const string DefaultPartition = "default";

    /// <summary>
    /// 分区键与随机串的拼接符
    /// </summary>
    private const char PartitionSeparator = '\u001f';
}

/// <summary>
/// 请求签名专用的随机串记录
/// </summary>
/// <remarks>
/// 与插件互调各用一份记录，容量互不占用。
/// </remarks>
internal sealed class FurionRequestSignatureNonceStore : IFurionNonceStore
{
    /// <summary>
    /// 随机串记录实现
    /// </summary>
    private readonly FurionRequestNonceStore _store;

    /// <summary>
    /// 初始化请求签名专用记录
    /// </summary>
    /// <param name="store">随机串记录实现</param>
    /// <exception cref="ArgumentNullException">记录为空时抛出</exception>
    public FurionRequestSignatureNonceStore(FurionRequestNonceStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>
    /// 当前仍有记录的分区数
    /// </summary>
    public int TrackedPartitionCount => _store.TrackedPartitionCount;

    /// <summary>
    /// 登记随机串并判定是否重放
    /// </summary>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="windowSeconds">防重放窗口秒数</param>
    /// <param name="partition">分区键，空表示共用一个默认分区</param>
    /// <returns>已用过、分区满或全表满时返回真</returns>
    public bool TryConsume(string nonce, int windowSeconds, string? partition = null) => _store.TryConsume(nonce, windowSeconds, partition);

    /// <summary>
    /// 把通用记录包装成请求签名专用记录
    /// </summary>
    /// <param name="store">随机串记录实现</param>
    public static implicit operator FurionRequestSignatureNonceStore(FurionRequestNonceStore store) => new(store);
}

/// <summary>
/// 插件互调专用的随机串记录
/// </summary>
/// <remarks>
/// 与请求签名各用一份记录，容量互不占用。
/// </remarks>
internal sealed class FurionPluginCallNonceStore : IFurionNonceStore
{
    /// <summary>
    /// 随机串记录实现
    /// </summary>
    private readonly FurionRequestNonceStore _store;

    /// <summary>
    /// 初始化插件互调专用记录
    /// </summary>
    /// <param name="store">随机串记录实现</param>
    /// <exception cref="ArgumentNullException">记录为空时抛出</exception>
    public FurionPluginCallNonceStore(FurionRequestNonceStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>
    /// 当前仍有记录的分区数
    /// </summary>
    public int TrackedPartitionCount => _store.TrackedPartitionCount;

    /// <summary>
    /// 登记随机串并判定是否重放
    /// </summary>
    /// <param name="nonce">一次性随机串</param>
    /// <param name="windowSeconds">防重放窗口秒数</param>
    /// <param name="partition">分区键，空表示共用一个默认分区</param>
    /// <returns>已用过、分区满或全表满时返回真</returns>
    public bool TryConsume(string nonce, int windowSeconds, string? partition = null) => _store.TryConsume(nonce, windowSeconds, partition);

    /// <summary>
    /// 把通用记录包装成插件互调专用记录
    /// </summary>
    /// <param name="store">随机串记录实现</param>
    public static implicit operator FurionPluginCallNonceStore(FurionRequestNonceStore store) => new(store);
}
