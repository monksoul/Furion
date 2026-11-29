// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件注册中心事件基类
/// </summary>
/// <remarks>
/// 这类事件无订阅者也写入事件观测缓冲。
/// </remarks>
public abstract class FurionPluginEvent : IFurionObservableEvent, IFurionEventAttribution, IFurionHostOnlyEvent
{
    /// <summary>
    /// 初始化插件注册中心事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    protected FurionPluginEvent(string pluginId) => PluginId = pluginId;

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; init; }

    /// <summary>
    /// 稳定错误码，成功事件为空
    /// </summary>
    public string? ErrorCode { get; init; }

    /// <inheritdoc />
    public virtual string? TargetPluginId => PluginId;

    /// <inheritdoc />
    public virtual string? Outcome => null;

    /// <inheritdoc />
    public long? DurationMs => null;

    /// <inheritdoc />
    public string? CorrelationId => null;

    /// <inheritdoc />
    public virtual string? Stage => null;

    /// <inheritdoc />
    public string? TenantId => null;
}
