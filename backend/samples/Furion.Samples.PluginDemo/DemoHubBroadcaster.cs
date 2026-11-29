// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 样板插件推送服务
/// </summary>
/// <remarks>
/// 供 hub 与插件后台面主动推送。
/// </remarks>
/// <param name="context">hub 上下文</param>
public sealed class DemoHubBroadcaster(IHubContext<DemoHub> context)
{
    /// <summary>
    /// 向全部连接广播
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task BroadcastAsync(string message) => context.Clients.All.SendAsync("Receive", message);
}
