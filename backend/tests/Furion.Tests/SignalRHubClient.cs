// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using System.Threading.Channels;

namespace Furion.Tests;

/// <summary>
/// SignalR 官方客户端测试工具
/// </summary>
/// <remarks>
/// 用官方 HubConnection 建立真实连接。
/// 推送消息按到达顺序入队，用 ReadAsync 限时取一条。
/// 连接与通道由调用方释放。
/// 供推送、分组、流式与传输用例断言客户端真实收到的消息。
/// </remarks>
internal static class SignalRHubClient
{
    /// <summary>
    /// 服务端推送目标名
    /// </summary>
    public const string ReceiveTarget = "Receive";

    /// <summary>
    /// 创建连接
    /// </summary>
    /// <param name="baseAddress">宿主基地址</param>
    /// <param name="path">hub 路径</param>
    /// <param name="accessToken">Bearer 令牌，空表示匿名</param>
    /// <param name="transports">传输类型，空表示默认</param>
    /// <returns>未启动的连接</returns>
    public static HubConnection Create(Uri baseAddress, string path, string? accessToken = null, HttpTransportType? transports = null)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(baseAddress, path), options =>
            {
                if (!string.IsNullOrEmpty(accessToken))
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }

                if (transports is not null)
                {
                    options.Transports = transports.Value;
                }
            })
            .WithServerTimeout(TimeSpan.FromMinutes(5))
            .Build();
    }

    /// <summary>
    /// 创建使用 MessagePack 协议的连接
    /// </summary>
    /// <param name="baseAddress">宿主基地址</param>
    /// <param name="path">hub 路径</param>
    /// <returns>未启动的连接</returns>
    public static HubConnection CreateMessagePack(Uri baseAddress, string path)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(baseAddress, path))
            .WithServerTimeout(TimeSpan.FromMinutes(5))
            .AddMessagePackProtocol()
            .Build();
    }

    /// <summary>
    /// 收集服务端推送
    /// </summary>
    /// <remarks>
    /// 订阅后返回可读端，消息按到达顺序入队。
    /// </remarks>
    /// <param name="connection">已建连接</param>
    /// <returns>推送内容可读端</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public static ChannelReader<string> Collect(HubConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var channel = Channel.CreateUnbounded<string>();
        connection.On<string>(ReceiveTarget, message => channel.Writer.TryWrite(message));
        return channel.Reader;
    }

    /// <summary>
    /// 限时读取一条推送
    /// </summary>
    /// <param name="reader">推送内容可读端</param>
    /// <param name="timeoutSeconds">等待上界秒数，默认 15 秒</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>推送内容</returns>
    /// <exception cref="TimeoutException">等待上界内没有推送时抛出</exception>
    public static async Task<string> ReadAsync(ChannelReader<string> reader, int timeoutSeconds = 15, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            return await reader.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("No server push arrived within the bounded window.");
        }
    }

    /// <summary>
    /// 限时断言没有推送
    /// </summary>
    /// <remarks>
    /// 窗口内没有消息即通过。
    /// 窗口内来消息即失败并给出内容。
    /// </remarks>
    /// <param name="reader">推送内容可读端</param>
    /// <param name="timeoutMilliseconds">观察窗口毫秒数，默认 1500 毫秒</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task AssertNoPushAsync(ChannelReader<string> reader, int timeoutMilliseconds = 1500, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(timeoutMilliseconds));
        try
        {
            var message = await reader.ReadAsync(timeout.Token);
            Assert.Fail("Unexpected server push: " + message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>
    /// 限时启动连接
    /// </summary>
    /// <remarks>
    /// 插件安装后端点可能稍后才可路由，按固定退避有界重试，超时即失败。
    /// </remarks>
    /// <param name="connection">连接</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public static async Task StartAsync(HubConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        const int attempts = 50;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await connection.StartAsync(cancellationToken);
                return;
            }
            catch (Exception exception) when (attempt < attempts && exception is HttpRequestException or InvalidOperationException)
            {
                await Task.Delay(100, cancellationToken);
            }
        }
    }
}
