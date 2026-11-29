// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 事件桥信封，跨进程传递一条事件消息
/// </summary>
/// <remarks>
/// 序列化后属性名是 camelCase。
/// </remarks>
/// <param name="Event">事件类型名</param>
/// <param name="Data">事件负载</param>
/// <param name="OccurredAtUtc">事件发生时间，UTC 时间</param>
/// <param name="TenantId">事件所属租户标识，默认空表示宿主域</param>
internal sealed record FurionEventBridgeEnvelope(string Event, object Data, DateTimeOffset OccurredAtUtc, string? TenantId = null);
