// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events.Records;

/// <summary>
/// 查询事件订阅时使用的过滤条件
/// </summary>
/// <remarks>
/// 三个条件可以任意组合。
/// 全部不填时返回当前作用域内的全部订阅。
/// </remarks>
public sealed record FurionEventSubscriptionQuery
{
    /// <summary>
    /// 插件标识过滤
    /// </summary>
    /// <remarks>
    /// 插件自己查询时自动限定为本插件，不能查别人的订阅。
    /// </remarks>
    public string? PluginId { get; init; }

    /// <summary>
    /// 租户标识过滤
    /// </summary>
    /// <remarks>
    /// 不填表示不过滤。
    /// 插件自己查询时自动限定为当前租户。
    /// </remarks>
    public string? TenantId { get; init; }

    /// <summary>
    /// 事件类型全名过滤
    /// </summary>
    /// <remarks>
    /// 不填表示不限事件类型。
    /// 值是类型全名，可长期保存。
    /// </remarks>
    public string? EventTypeName { get; init; }
}
