// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一个发现来源在运行时的登记状态
/// </summary>
internal sealed class FurionDiscoverySourceEntry
{
    /// <summary>
    /// 初始化发现来源条目
    /// </summary>
    /// <param name="source">发现来源</param>
    /// <exception cref="ArgumentNullException">来源为空时抛出</exception>
    public FurionDiscoverySourceEntry(FurionDiscoverySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Source = source;
    }

    /// <summary>
    /// 发现来源
    /// </summary>
    public FurionDiscoverySource Source { get; }

    /// <summary>
    /// 可装载类型清单，默认空
    /// </summary>
    public IReadOnlyList<Type> Types { get; set; } = [];

    /// <summary>
    /// 撤销句柄清单，默认空
    /// </summary>
    public List<IFurionDiscoveryLoadHandle> Handles { get; } = [];

    /// <summary>
    /// 已写入的观测记录，默认空
    /// </summary>
    public List<FurionDiscoveryRecord> Records { get; } = [];

    /// <summary>
    /// 待广播的装载失败命中，默认空
    /// </summary>
    public List<FurionDiscoveryMatch> FailedMatches { get; } = [];

    /// <summary>
    /// 扫描类型数
    /// </summary>
    public int Scanned { get; set; }

    /// <summary>
    /// 装载成功条数
    /// </summary>
    public int Loaded { get; set; }

    /// <summary>
    /// 装载失败条数
    /// </summary>
    public int Failed { get; set; }

    /// <summary>
    /// 是否按装载失败拒绝
    /// </summary>
    public bool Rejected { get; set; }

    /// <summary>
    /// 装载耗时
    /// </summary>
    public TimeSpan Elapsed { get; set; }

    /// <summary>
    /// 退役是否已开始
    /// </summary>
    private int _retirementStarted;

    /// <summary>
    /// 仍持有本来源的登记句柄数，默认 0
    /// </summary>
    private int _registrations;

    /// <summary>
    /// 登记句柄数加一
    /// </summary>
    internal void AddRegistration() => Interlocked.Increment(ref _registrations);

    /// <summary>
    /// 登记句柄数减一
    /// </summary>
    /// <returns>计数从 1 变为 0 时返回真</returns>
    internal bool TryReleaseRegistration()
    {
        while (true)
        {
            var current = Volatile.Read(ref _registrations);
            if (current <= 0)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _registrations, current - 1, current) == current)
            {
                return current == 1;
            }
        }
    }

    /// <summary>
    /// 尝试开始退役
    /// </summary>
    /// <remarks>
    /// 并发调用只有一个返回真。
    /// </remarks>
    /// <returns>本次调用开始退役返回真</returns>
    internal bool TryBeginRetirement() => Interlocked.Exchange(ref _retirementStarted, 1) == 0;
}
