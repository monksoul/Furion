// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 问候事件负载
/// </summary>
/// <param name="Message">消息内容</param>
/// <param name="OccurredAtUtc">发生时间</param>
public sealed record DemoPingEvent(string Message, DateTimeOffset OccurredAtUtc);
