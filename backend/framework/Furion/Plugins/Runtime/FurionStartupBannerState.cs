// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 启动横幅计时器，记录插件启动起点
/// </summary>
/// <remarks>
/// 没有标记过起点时耗时为零。
/// </remarks>
internal sealed class FurionStartupBannerState
{
    /// <summary>
    /// 启动阶段起点时间戳，未标记时为零
    /// </summary>
    private long _startedAt;

    /// <summary>
    /// 标记启动阶段起点
    /// </summary>
    /// <remarks>
    /// 重复标记只保留最早一次。
    /// </remarks>
    public void MarkStarted() => Interlocked.CompareExchange(ref _startedAt, Stopwatch.GetTimestamp(), 0);

    /// <summary>
    /// 从标记起点到现在的耗时，未标记时为零
    /// </summary>
    public TimeSpan Elapsed
    {
        get
        {
            var startedAt = Volatile.Read(ref _startedAt);
            return startedAt == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(startedAt);
        }
    }
}
