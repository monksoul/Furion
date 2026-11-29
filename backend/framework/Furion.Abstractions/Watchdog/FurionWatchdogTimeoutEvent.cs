// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Watchdog;

/// <summary>
/// 看门狗超时事件
/// </summary>
/// <remarks>
/// 每次判定超时后发出。
/// 没有订阅者也写入事件观测缓冲。
/// </remarks>
/// <param name="Record">本次超时记录</param>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed record FurionWatchdogTimeoutEvent(FurionWatchdogTimeoutRecord Record) : IFurionObservableEvent, IFurionEventAttribution, IFurionHostOnlyEvent
{
    /// <inheritdoc />
    public string? TargetPluginId => Record.PluginId;

    /// <inheritdoc />
    public string? Outcome => "timed_out";

    /// <inheritdoc />
    /// <remarks>
    /// 取 <see cref="FurionWatchdogTimeoutRecord.Elapsed"/> 的整毫秒数。
    /// </remarks>
    public long? DurationMs => (long)Record.Elapsed.TotalMilliseconds;

    /// <inheritdoc />
    public string? ErrorCode => FurionDefaults.WatchdogTimeoutCode;

    /// <inheritdoc />
    public string? CorrelationId => null;

    /// <inheritdoc />
    public string? Stage => Record.Phase;

    /// <inheritdoc />
    public string? TenantId => null;
}
