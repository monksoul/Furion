// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events.Records;

/// <summary>
/// 一条事件订阅的快照
/// </summary>
/// <param name="SubscriptionId">订阅标识</param>
/// <param name="EventType">事件类型全名，含命名空间</param>
/// <param name="PluginId">插件标识，传空表示宿主自建订阅</param>
/// <param name="TenantId">租户标识，传空表示宿主域</param>
/// <param name="AllEvents">是否订阅全部事件</param>
/// <param name="SubscribedAtUtc">订阅登记时刻，UTC 时间</param>
public sealed record FurionEventSubscriptionSnapshot(
    string SubscriptionId,
    string EventType,
    string? PluginId,
    string? TenantId,
    bool AllEvents,
    DateTimeOffset SubscribedAtUtc);
