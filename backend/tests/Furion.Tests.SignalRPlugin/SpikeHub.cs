// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 探针用的 hub，验证插件里注入服务和推送消息
/// </summary>
/// <remarks>
/// hub 是 SignalR 里服务端处理客户端调用的类型，客户端按方法名调用它的公开方法。
/// 推送分两类，一类经插件推送服务，一类经 Hub.Clients 发。
/// 构造依赖插件按请求作用域服务和插件推送服务。
/// </remarks>
/// <param name="scoped">插件按请求作用域服务</param>
/// <param name="push">插件推送服务</param>
public sealed class SpikeHub(ISignalRPluginScopedService scoped, SignalRPushService push) : Hub
{
    /// <summary>
    /// 返回插件作用域标记与实例标识
    /// </summary>
    /// <returns>插件作用域标记与本次实例标识</returns>
    public string Ping() => "pong:" + scoped.Marker + ":" + scoped.InstanceId;

    /// <summary>
    /// 挂起直到连接中止
    /// </summary>
    /// <remarks>
    /// 验证单次 hub 调用按调用限时隔离，调用失败后连接仍可用。
    /// </remarks>
    /// <returns>连接中止时以取消收场的任务</returns>
    public Task Hang() => Task.Delay(Timeout.InfiniteTimeSpan, Context.ConnectionAborted);

    /// <summary>
    /// 经插件推送服务向全部连接广播
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushAll(string message) => push.PushAllAsync(message);

    /// <summary>
    /// 经插件推送服务向指定连接发送
    /// </summary>
    /// <param name="connectionId">目标连接标识</param>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushClient(string connectionId, string message) => push.PushClientAsync(connectionId, message);

    /// <summary>
    /// 经插件推送服务向组内连接广播
    /// </summary>
    /// <param name="group">目标组名</param>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushGroup(string group, string message) => push.PushGroupAsync(group, message);

    /// <summary>
    /// 向本次调用方推送
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushCaller(string message) => Clients.Caller.SendAsync("Receive", "caller:" + message);

    /// <summary>
    /// 向除本次调用方之外的连接推送
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>推送完成的任务</returns>
    public Task PushOthers(string message) => Clients.Others.SendAsync("Receive", "others:" + message);

    /// <summary>
    /// 把本次连接加入组
    /// </summary>
    /// <param name="group">组名</param>
    /// <returns>加组完成的任务</returns>
    public Task JoinGroup(string group) => Groups.AddToGroupAsync(Context.ConnectionId, group);

    /// <summary>
    /// 把本次连接移出组
    /// </summary>
    /// <param name="group">组名</param>
    /// <returns>移组完成的任务</returns>
    public Task LeaveGroup(string group) => Groups.RemoveFromGroupAsync(Context.ConnectionId, group);

    /// <summary>
    /// 投递一条后台推送
    /// </summary>
    /// <param name="message">推送内容</param>
    /// <returns>入队成功返回真</returns>
    public bool EnqueueBackground(string message) => push.EnqueueBackground(message);

    /// <summary>
    /// 返回服务端流
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式返回的字符串序列</returns>
    public async IAsyncEnumerable<string> Stream([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var index = 0; index < 3; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return "item-" + index;
            await Task.Yield();
        }
    }

    /// <summary>
    /// 返回元素之间有较长间隔的服务端流
    /// </summary>
    /// <remarks>
    /// 验证服务端流的枚举阶段不受单次调用限时约束。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>流式返回的字符串序列</returns>
    public async IAsyncEnumerable<string> SlowStream([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return "slow-0";
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        yield return "slow-1";
    }

    /// <summary>
    /// 消费客户端流并返回元素个数
    /// </summary>
    /// <param name="source">客户端流</param>
    /// <returns>元素个数文本</returns>
    public async Task<string> Count(ChannelReader<string> source)
    {
        var count = 0;
        await foreach (var _ in source.ReadAllAsync())
        {
            count++;
        }

        return "count=" + count;
    }
}

/// <summary>
/// 加了原生授权标注的探针 hub
/// </summary>
/// <remarks>
/// 类上的 Authorize 特性要求调用前先通过认证。
/// 未通过认证的调用会被拒绝。
/// </remarks>
[Authorize]
public sealed class SecureHub : Hub
{
    /// <summary>
    /// 返回固定字符串 secure-pong
    /// </summary>
    /// <returns>固定字符串 secure-pong</returns>
    public string Ping() => "secure-pong";
}
