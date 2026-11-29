// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 保留身份被强制放行事件
/// </summary>
/// <remarks>
/// 管理员强制放行保留前缀或特权挂载槽时发布。
/// 不代表签名可信，大脑自身的标识不会触发本事件。
/// </remarks>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed class FurionReservedIdentityOverriddenEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化保留身份强制放行事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">安装版本</param>
    /// <param name="mountAt">挂载槽位小写标识</param>
    /// <param name="reason">保留身份原因，取保留前缀或特权挂载槽</param>
    /// <param name="operatorName">触发放行的已认证操作者名，未知时为空</param>
    /// <param name="occurredAtUtc">事件发生时间，UTC</param>
    public FurionReservedIdentityOverriddenEvent(string pluginId, string version, string? mountAt, string reason, string? operatorName, DateTimeOffset occurredAtUtc) : base(pluginId)
    {
        Version = version;
        MountAt = mountAt;
        Reason = reason;
        OperatorName = operatorName;
        OccurredAtUtc = occurredAtUtc;
        ErrorCode = FurionDefaults.PluginReservedIdentityOverriddenCode;
    }

    /// <inheritdoc />
    public override string? Outcome => "overridden";

    /// <summary>
    /// 安装版本
    /// </summary>
    public string Version { get; init; }

    /// <summary>
    /// 挂载槽位小写标识
    /// </summary>
    public string? MountAt { get; init; }

    /// <summary>
    /// 保留身份原因
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    /// 触发放行的已认证操作者名
    /// </summary>
    public string? OperatorName { get; init; }

    /// <summary>
    /// 事件发生时间
    /// </summary>
    public DateTimeOffset OccurredAtUtc { get; init; }
}
