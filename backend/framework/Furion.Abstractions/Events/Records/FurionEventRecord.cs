// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events.Records;

/// <summary>
/// 观测缓冲里的一条事件快照
/// </summary>
/// <remarks>
/// 负载 JSON 超过上限会被截断。
/// 截断结果可能不是合法 JSON。
/// </remarks>
public sealed record FurionEventRecord
{
    /// <summary>
    /// 初始化事件记录
    /// </summary>
    /// <param name="eventId">事件标识，一条事件一个编号</param>
    /// <param name="timestampUtc">事件发生时刻，UTC 时间</param>
    /// <param name="pluginId">插件标识，为空表示大脑自身发出的事件</param>
    /// <param name="eventType">事件类型全名，含命名空间</param>
    /// <param name="level">事件严重级别</param>
    /// <param name="message">事件的英文描述</param>
    /// <param name="payload">事件负载的 JSON 字符串，没有负载时为空</param>
    /// <param name="targetPluginId">目标插件标识，不针对某个插件时为空</param>
    /// <param name="outcome">处理结果，没有时为空</param>
    /// <param name="durationMs">耗时毫秒，没有计时时为空</param>
    /// <param name="errorCode">稳定错误码，成功时为空</param>
    /// <param name="correlationId">同一操作共用关联标识，没有时为空</param>
    /// <param name="stage">所处阶段，没有时为空</param>
    /// <param name="tenantId">租户标识，不区分租户时为空</param>
    /// <exception cref="ArgumentNullException">事件类型或消息为 null 时抛出</exception>
    /// <exception cref="ArgumentException">事件类型或消息为空或只含空白时抛出</exception>
    public FurionEventRecord(
        Guid eventId,
        DateTimeOffset timestampUtc,
        string? pluginId,
        string eventType,
        LogLevel level,
        string message,
        string? payload,
        string? targetPluginId = null,
        string? outcome = null,
        long? durationMs = null,
        string? errorCode = null,
        string? correlationId = null,
        string? stage = null,
        string? tenantId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        EventId = eventId;
        TimestampUtc = timestampUtc;
        PluginId = pluginId;
        EventType = eventType;
        Level = level;
        Message = message;
        Payload = payload;
        TargetPluginId = targetPluginId;
        Outcome = outcome;
        DurationMs = durationMs;
        ErrorCode = errorCode;
        CorrelationId = correlationId;
        Stage = stage;
        TenantId = tenantId;
    }

    /// <summary>
    /// 事件标识，一条事件一个编号
    /// </summary>
    public Guid EventId { get; }

    /// <summary>
    /// 事件发生时刻，UTC 时间
    /// </summary>
    public DateTimeOffset TimestampUtc { get; }

    /// <summary>
    /// 插件标识，为空表示大脑自身发出的事件
    /// </summary>
    public string? PluginId { get; }

    /// <summary>
    /// 事件类型全名，含命名空间
    /// </summary>
    public string EventType { get; }

    /// <summary>
    /// 事件严重级别
    /// </summary>
    public LogLevel Level { get; }

    /// <summary>
    /// 事件的英文描述
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// 事件负载的 JSON，没有负载时为空
    /// </summary>
    public string? Payload { get; }

    /// <summary>
    /// 目标插件标识，不针对某个插件时为空
    /// </summary>
    public string? TargetPluginId { get; }

    /// <summary>
    /// 处理结果，没有时为空
    /// </summary>
    public string? Outcome { get; }

    /// <summary>
    /// 耗时毫秒，没有计时时为空
    /// </summary>
    public long? DurationMs { get; }

    /// <summary>
    /// 稳定错误码，成功时为空
    /// </summary>
    public string? ErrorCode { get; }

    /// <summary>
    /// 同一操作共用关联标识，没有时为空
    /// </summary>
    public string? CorrelationId { get; }

    /// <summary>
    /// 所处阶段，没有时为空
    /// </summary>
    public string? Stage { get; }

    /// <summary>
    /// 租户标识，不区分租户时为空
    /// </summary>
    public string? TenantId { get; }
}
