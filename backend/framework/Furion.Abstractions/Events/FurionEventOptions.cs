// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 事件总线的配置项
/// </summary>
/// <remarks>
/// 配置节 <c>Furion:Events</c>。
/// 分区队列超过上界就直接失败，不排队等待。
/// </remarks>
public sealed class FurionEventOptions
{
    /// <summary>
    /// 单个事件处理器的执行限时
    /// </summary>
    /// <remarks>
    /// 超时后取消这次处理并记为失败。
    /// 超时不会阻塞其他订阅者。
    /// 默认 5 秒。
    /// </remarks>
    public TimeSpan HandlerTimeout { get; set; } = FurionDefaults.EventHandlerTimeout;

    /// <summary>
    /// 分区内允许的执行中事件数上界
    /// </summary>
    /// <remarks>
    /// 默认 4096，超过这个数就失败。
    /// </remarks>
    public int MaxPartitionQueueDepth { get; set; } = 4096;

    /// <summary>
    /// 无序广播时同时执行的处理器数量上限
    /// </summary>
    /// <remarks>
    /// 默认 64，超出的处理器分批执行。
    /// 有序投递不受本上限影响。
    /// </remarks>
    public int MaxConcurrentHandlers { get; set; } = 64;

    /// <summary>
    /// 同一调用链允许的事件发布深度上界
    /// </summary>
    /// <remarks>
    /// 处理器内再发布事件会加深调用链，超过本值立即失败。
    /// 默认 8。
    /// </remarks>
    public int MaxPublishDepth { get; set; } = 8;

    /// <summary>
    /// 低于 <see cref="LogLevel.Warning" /> 的事件采样率
    /// </summary>
    /// <remarks>
    /// 取值 0 到 1，默认 1 表示全量采集，0 表示不采集。
    /// <see cref="LogLevel.Warning" /> 与更高级别的事件始终采集，不受本值影响。
    /// </remarks>
    public double CaptureSampleRate { get; set; } = 1.0;

    /// <summary>
    /// 校验各项配置是否合理
    /// </summary>
    /// <remarks>
    /// 启动时调用，值不合法就拒绝启动。
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">任一上限小于 1、处理器限时不是正数或采样率不在 0 到 1 之间时抛出</exception>
    internal void Validate()
    {
        if (MaxConcurrentHandlers < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxConcurrentHandlers), "The maximum concurrent handler count must be at least 1.");
        }

        if (MaxPartitionQueueDepth < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxPartitionQueueDepth), "The maximum partition queue depth must be at least 1.");
        }

        if (MaxPublishDepth < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxPublishDepth), "The maximum event publish depth must be at least 1.");
        }

        if (HandlerTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(HandlerTimeout), "The event handler timeout must be greater than zero.");
        }

        if (double.IsNaN(CaptureSampleRate) || CaptureSampleRate is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(CaptureSampleRate), "The event capture sample rate must be between 0 and 1.");
        }
    }
}
