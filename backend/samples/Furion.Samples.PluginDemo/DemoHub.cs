// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 样板 SignalR hub
/// </summary>
/// <remarks>
/// 演示插件内挂载 hub、调用返回值与经 <see cref="IHubContext{THub}"/> 的服务端推送。
/// </remarks>
/// <param name="push">插件推送服务</param>
public sealed class DemoHub(DemoHubBroadcaster push) : Hub
{
    /// <summary>
    /// 返回固定文本
    /// </summary>
    /// <returns>固定文本</returns>
    public string Ping() => "hello-from-demo-hub";

    /// <summary>
    /// 向全部连接广播消息
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task Broadcast(string message) => push.BroadcastAsync(message);
}
