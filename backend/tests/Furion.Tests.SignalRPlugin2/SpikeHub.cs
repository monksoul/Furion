// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;

namespace Furion.Tests.SignalRPlugin2;

/// <summary>
/// 与第一个探针插件同名的 hub
/// </summary>
/// <remarks>
/// hub 是 SignalR 里服务端处理客户端调用的类型，客户端按方法名调用它的公开方法。
/// 类型名和路由与第一个探针插件的 hub 相同。
/// </remarks>
/// <param name="push">本插件推送服务</param>
public sealed class SpikeHub(SignalRPushService push) : Hub
{
    /// <summary>
    /// 返回本插件标记
    /// </summary>
    /// <returns>插件标记</returns>
    public string Ping() => "pong:signalr-plugin2";

    /// <summary>
    /// 经本插件推送服务向全部连接广播
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushAll(string message) => push.PushAllAsync(message);
}
