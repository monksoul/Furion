// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 事件处理器一次调用的结局
/// </summary>
/// <remarks>
/// 超时、取消与处理器异常都归一为结局返回。
/// 事件总线在需要传播取消时把取消结局转成取消异常抛出。
/// </remarks>
internal enum FurionEventHandlerOutcome
{
    /// <summary>
    /// 在限时内成功完成
    /// </summary>
    Delivered,

    /// <summary>
    /// 被归属取消源或发布方取消
    /// </summary>
    Canceled,

    /// <summary>
    /// 处理器抛出异常或自行取消
    /// </summary>
    Faulted,

    /// <summary>
    /// 超过限时上限被放弃
    /// </summary>
    TimedOut,
}
