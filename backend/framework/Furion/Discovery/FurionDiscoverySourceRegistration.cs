// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一个发现来源的登记句柄
/// </summary>
/// <remarks>
/// 最后一个句柄释放时撤销这个来源的全部装载。
/// 重复释放同一个句柄只生效一次。
/// 登记时没有生效的来源，释放时不做任何事。
/// </remarks>
internal sealed class FurionDiscoverySourceRegistration : IDisposable
{
    /// <summary>
    /// 发现中枢
    /// </summary>
    private readonly FurionDiscoveryHub _hub;

    /// <summary>
    /// 来源条目
    /// </summary>
    private readonly FurionDiscoverySourceEntry _entry;

    /// <summary>
    /// 是否已登记生效
    /// </summary>
    private readonly bool _registered;

    /// <summary>
    /// 释放标志
    /// </summary>
    private int _released;

    /// <summary>
    /// 初始化来源登记
    /// </summary>
    /// <param name="hub">发现中枢</param>
    /// <param name="entry">来源条目</param>
    /// <param name="registered">是否已登记生效</param>
    /// <param name="scanned">扫描类型数</param>
    /// <param name="loaded">装载成功条数</param>
    /// <param name="failed">装载失败条数</param>
    /// <param name="elapsed">装载耗时</param>
    public FurionDiscoverySourceRegistration(
        FurionDiscoveryHub hub,
        FurionDiscoverySourceEntry entry,
        bool registered,
        int scanned,
        int loaded,
        int failed,
        TimeSpan elapsed)
    {
        _hub = hub;
        _entry = entry;
        _registered = registered;
        Scanned = scanned;
        Loaded = loaded;
        Failed = failed;
        Elapsed = elapsed;
        if (registered)
        {
            entry.AddRegistration();
        }
    }

    /// <summary>
    /// 发现来源
    /// </summary>
    public FurionDiscoverySource Source => _entry.Source;

    /// <summary>
    /// 是否已登记生效
    /// </summary>
    public bool Registered => _registered;

    /// <summary>
    /// 扫描类型数
    /// </summary>
    public int Scanned { get; }

    /// <summary>
    /// 装载成功条数
    /// </summary>
    public int Loaded { get; }

    /// <summary>
    /// 装载失败条数
    /// </summary>
    public int Failed { get; }

    /// <summary>
    /// 装载耗时
    /// </summary>
    public TimeSpan Elapsed { get; }

    /// <summary>
    /// 按退役缘由释放登记句柄
    /// </summary>
    /// <param name="reason">退役缘由</param>
    public void Release(FurionDiscoveryRetireReason reason)
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return;
        }

        if (_registered)
        {
            _hub.Unregister(_entry, reason);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Release(FurionDiscoveryRetireReason.Retired);
}
