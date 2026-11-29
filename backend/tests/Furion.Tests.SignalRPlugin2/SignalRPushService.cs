// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;

namespace Furion.Tests.SignalRPlugin2;

/// <summary>
/// 第二个探针插件的推送服务
/// </summary>
/// <remarks>
/// 推送只走本插件容器里的 hub 上下文。
/// 两个插件的连接不会混在一起。
/// </remarks>
/// <param name="context">插件容器里解析出的 hub 上下文</param>
public sealed class SignalRPushService(IHubContext<SpikeHub> context)
{
    /// <summary>
    /// 向全部连接广播
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushAllAsync(string message) => context.Clients.All.SendAsync("Receive", message);
}
