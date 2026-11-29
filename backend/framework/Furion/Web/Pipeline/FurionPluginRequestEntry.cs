// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 处理中请求的登记条目
/// </summary>
/// <param name="cancellation">请求取消信号源</param>
/// <param name="longLived">是否长连接请求</param>
internal sealed class FurionPluginRequestEntry(CancellationTokenSource cancellation, bool longLived)
{
    /// <summary>
    /// 在途排空计数标记
    /// </summary>
    private int _drainCounted = longLived ? 0 : 1;

    /// <summary>
    /// 请求取消信号源
    /// </summary>
    public CancellationTokenSource Cancellation { get; } = cancellation;

    /// <summary>
    /// 是否长连接请求
    /// </summary>
    public bool LongLived { get; } = longLived;

    /// <summary>
    /// 取走本请求的在途排空计数
    /// </summary>
    /// <remarks>
    /// 长连接请求不参与排空计数，始终返回假。
    /// </remarks>
    /// <returns>取走计数返回真，已被取走返回假</returns>
    public bool TryTakeDrainCount() => Interlocked.Exchange(ref _drainCounted, 0) == 1;
}
