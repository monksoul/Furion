// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 宿主进程控制契约
/// </summary>
internal interface IFurionHostProcessControl
{
    /// <summary>
    /// 停机前等待时长
    /// </summary>
    TimeSpan StopDelay { get; }

    /// <summary>
    /// 启动新实例并等待就绪
    /// </summary>
    /// <remarks>
    /// 准备信号前失败不停旧实例，准备后失败不可回滚。
    /// 准备信号后当前实例已安排停机，就绪等待不接受取消。
    /// 返回真表示新实例已就绪。
    /// </remarks>
    /// <param name="startInfo">新实例启动信息</param>
    /// <param name="onLaunched">新进程已创建、等待就绪前执行的回调，空时跳过</param>
    /// <param name="lifecycleOptions">宿主生命周期等待预算，空时使用默认值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>启动结果与失败说明</returns>
    /// <exception cref="ArgumentNullException">启动信息为空时抛出</exception>
    /// <exception cref="OperationCanceledException">启动与准备阶段取消时抛出</exception>
    Task<(bool Success, string? FailureReason)> TryStartAsync(ProcessStartInfo startInfo, Action? onLaunched = null, FurionHostLifecycleOptions? lifecycleOptions = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 退出当前进程
    /// </summary>
    /// <param name="exitCode">退出码</param>
    void Exit(int exitCode);
}
