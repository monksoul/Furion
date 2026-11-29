// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events.Records;

/// <summary>
/// 事件负载可提供的归因信息
/// </summary>
/// <remarks>
/// 实现后这些字段会写进事件记录，只影响记录，不改变投递目标。
/// 不知道的字段返回空即可。
/// </remarks>
public interface IFurionEventAttribution
{
    /// <summary>
    /// 目标插件标识，事件不针对某个插件时为空
    /// </summary>
    string? TargetPluginId { get; }

    /// <summary>
    /// 处理结果，没有结果时为空
    /// </summary>
    string? Outcome { get; }

    /// <summary>
    /// 耗时毫秒，没有计时时为空
    /// </summary>
    long? DurationMs { get; }

    /// <summary>
    /// 稳定错误码，成功时为空
    /// </summary>
    string? ErrorCode { get; }

    /// <summary>
    /// 同一操作共用关联标识，没有时为空
    /// </summary>
    string? CorrelationId { get; }

    /// <summary>
    /// 所处阶段，没有时为空
    /// </summary>
    string? Stage { get; }

    /// <summary>
    /// 租户标识，不区分租户时为空
    /// </summary>
    string? TenantId { get; }
}
