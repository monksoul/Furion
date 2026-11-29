// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;
using System.Threading.Channels;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 向客户端主动推送消息的服务
/// </summary>
/// <remarks>
/// 注入的是 hub 上下文，不用等客户端先发起调用就能推送。
/// 后台推送队列上限 64 条，队列满时丢弃最旧的一条，调用方不会被堵住。
/// </remarks>
/// <param name="context">插件容器里解析出的 hub 上下文</param>
public sealed class SignalRPushService(IHubContext<SpikeHub> context)
{
    /// <summary>
    /// 后台推送队列
    /// </summary>
    private readonly Channel<string> _background = Channel.CreateBounded<string>(new BoundedChannelOptions(64)
    {
        FullMode = BoundedChannelFullMode.DropOldest
    });

    /// <summary>
    /// 向全部连接广播
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushAllAsync(string message) => context.Clients.All.SendAsync("Receive", message);

    /// <summary>
    /// 向指定连接发送
    /// </summary>
    /// <param name="connectionId">目标连接标识</param>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushClientAsync(string connectionId, string message) => context.Clients.Client(connectionId).SendAsync("Receive", message);

    /// <summary>
    /// 向组内连接广播
    /// </summary>
    /// <param name="group">目标组名</param>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushGroupAsync(string group, string message) => context.Clients.Group(group).SendAsync("Receive", message);

    /// <summary>
    /// 投递一条后台推送
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>入队成功返回 true</returns>
    public bool EnqueueBackground(string message) => _background.Writer.TryWrite("background:" + message);

    /// <summary>
    /// 读取后台推送队列
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>后台推送内容异步序列</returns>
    public IAsyncEnumerable<string> ReadBackgroundAsync(CancellationToken cancellationToken) => _background.Reader.ReadAllAsync(cancellationToken);
}
