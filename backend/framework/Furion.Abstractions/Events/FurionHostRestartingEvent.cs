// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 宿主即将重启事件
/// </summary>
/// <remarks>
/// 受管自重启在拉起新实例前发布一次。
/// 只允许大脑发布，任意插件可经事件总线订阅。
/// </remarks>
public sealed class FurionHostRestartingEvent : IFurionHostOnlyEvent
{
    /// <summary>
    /// 初始化宿主即将重启事件
    /// </summary>
    /// <param name="occurredAtUtc">事件发生时刻</param>
    /// <param name="requestedBy">发起重启的来源，默认 host</param>
    /// <exception cref="ArgumentException">来源为空或只含空白时抛出</exception>
    public FurionHostRestartingEvent(DateTimeOffset occurredAtUtc, string requestedBy = "host")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedBy);
        OccurredAtUtc = occurredAtUtc;
        RequestedBy = requestedBy;
    }

    /// <summary>
    /// 事件发生时刻
    /// </summary>
    public DateTimeOffset OccurredAtUtc { get; }

    /// <summary>
    /// 发起重启的来源
    /// </summary>
    public string RequestedBy { get; }
}
