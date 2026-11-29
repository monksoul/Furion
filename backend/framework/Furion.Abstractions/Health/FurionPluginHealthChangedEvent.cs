// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Health;

/// <summary>
/// 插件整体健康状态发生变化时发布的事件
/// </summary>
/// <remarks>
/// 插件健康状态在健康、降级、不健康之间变化时发布一次。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Previous">变化前的健康状态</param>
/// <param name="Current">变化后的健康状态</param>
/// <param name="Reason">触发变化的检查项摘要，默认空</param>
public sealed record FurionPluginHealthChangedEvent(string PluginId, HealthStatus Previous, HealthStatus Current, string? Reason = null) : IFurionHostOnlyEvent;
