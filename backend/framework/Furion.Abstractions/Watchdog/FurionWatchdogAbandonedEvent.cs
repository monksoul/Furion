// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Watchdog;

/// <summary>
/// 看门狗放弃观察事件
/// </summary>
/// <remarks>
/// 调用超时被放弃后，任务最终结束时发出本事件。
/// 没有订阅者也写入事件观测缓冲。
/// </remarks>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Phase">阶段名</param>
/// <param name="ObservedOutcome">结局标记，取 <c>Completed</c>、<c>OperationCanceledException</c> 或异常类型名</param>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed record FurionWatchdogAbandonedEvent(string PluginId, string Phase, string ObservedOutcome) : IFurionObservableEvent, IFurionEventAttribution, IFurionHostOnlyEvent
{
    /// <inheritdoc />
    public string? TargetPluginId => PluginId;

    /// <inheritdoc />
    public string? Outcome => ObservedOutcome;

    /// <inheritdoc />
    public long? DurationMs => null;

    /// <inheritdoc />
    public string? ErrorCode => FurionDefaults.WatchdogAbandonedCode;

    /// <inheritdoc />
    public string? CorrelationId => null;

    /// <inheritdoc />
    public string? Stage => Phase;

    /// <inheritdoc />
    public string? TenantId => null;
}
