// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件隔离事件
/// </summary>
/// <remarks>
/// 激活失败、进程型插件意外退出或调用超时累积后发布。
/// 原因码同时作为错误码。
/// </remarks>
[FurionEventLogLevel(LogLevel.Error)]
public sealed class FurionPluginQuarantinedEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化插件隔离事件
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="reasonCode">隔离原因错误码</param>
    /// <param name="phase">隔离发生的阶段名</param>
    public FurionPluginQuarantinedEvent(string pluginId, string reasonCode, string? phase) : base(pluginId)
    {
        ReasonCode = reasonCode;
        Phase = phase;
        ErrorCode = reasonCode;
    }

    /// <summary>
    /// 隔离原因错误码
    /// </summary>
    public string ReasonCode { get; init; }

    /// <summary>
    /// 隔离发生的阶段名
    /// </summary>
    public string? Phase { get; init; }

    /// <inheritdoc />
    public override string? Outcome => "quarantined";
}
