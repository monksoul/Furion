// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 手工拼装的 SignalR 测试客户端
/// </summary>
/// <remarks>
/// 协商指连接前向服务端换取连接令牌的请求。
/// 自己做协商、WebSocket 握手与 JSON 协议帧收发，不依赖官方客户端库。
/// 连接由调用方关闭。
/// 供 hub 探针与授权用例共用。
/// </remarks>
internal static class SignalRTestClient
{
    /// <summary>
    /// 记录分隔符
    /// </summary>
    public const char RecordSeparator = (char)0x1e;

    /// <summary>
    /// 单次调用与单帧接收的等待上限
    /// </summary>
    /// <remarks>
    /// 服务端不回完成帧或只发心跳时，测试在 10 秒内失败而不是挂到程序集超时。
    /// </remarks>
    private static readonly TimeSpan s_callTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 匿名请求协商并返回连接令牌
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">hub 路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>连接令牌</returns>
    public static Task<string> NegotiateAsync(HttpClient client, string path, CancellationToken cancellationToken) =>
        NegotiateAsync(client, path, null, cancellationToken);

    /// <summary>
    /// 请求协商并返回连接令牌
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">hub 路径</param>
    /// <param name="bearerToken">Bearer 令牌，空表示匿名协商</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>连接令牌</returns>
    /// <exception cref="HttpRequestException">协商响应非成功状态码时抛出</exception>
    public static async Task<string> NegotiateAsync(HttpClient client, string path, string? bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path + "/negotiate?negotiateVersion=1");
        if (!string.IsNullOrEmpty(bearerToken))
        {
            request.Headers.Authorization = new("Bearer", bearerToken);
        }

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (document.RootElement.TryGetProperty("connectionToken", out var token))
        {
            return token.GetString()!;
        }

        return document.RootElement.GetProperty("connectionId").GetString()!;
    }

    /// <summary>
    /// 匿名建立 WebSocket 连接并完成 SignalR JSON 协议握手
    /// </summary>
    /// <param name="baseAddress">宿主基地址</param>
    /// <param name="path">hub 路径</param>
    /// <param name="connectionToken">连接令牌</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已握手的 WebSocket</returns>
    public static Task<ClientWebSocket> ConnectAsync(Uri baseAddress, string path, string connectionToken, CancellationToken cancellationToken) =>
        ConnectAsync(baseAddress, path, connectionToken, null, cancellationToken);

    /// <summary>
    /// 建立 WebSocket 连接并完成 SignalR JSON 协议握手
    /// </summary>
    /// <param name="baseAddress">宿主基地址</param>
    /// <param name="path">hub 路径</param>
    /// <param name="connectionToken">连接令牌</param>
    /// <param name="bearerToken">Bearer 令牌，空表示匿名连接</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已握手的 WebSocket</returns>
    public static async Task<ClientWebSocket> ConnectAsync(Uri baseAddress, string path, string connectionToken, string? bearerToken, CancellationToken cancellationToken)
    {
        var socket = new ClientWebSocket();
        if (!string.IsNullOrEmpty(bearerToken))
        {
            socket.Options.SetRequestHeader("Authorization", "Bearer " + bearerToken);
        }

        var scheme = baseAddress.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
        var uri = new Uri($"{scheme}://{baseAddress.Authority}{path}?id={connectionToken}");
        await socket.ConnectAsync(uri, cancellationToken);
        await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}" + RecordSeparator), WebSocketMessageType.Text, true, cancellationToken);
        await ReceiveTextAsync(socket, cancellationToken);
        return socket;
    }

    /// <summary>
    /// 调用 hub 方法并等待成功结果
    /// </summary>
    /// <param name="socket">已握手的 WebSocket</param>
    /// <param name="target">方法名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用结果</returns>
    /// <exception cref="InvalidOperationException">调用未成功完成时抛出</exception>
    public static async Task<string> InvokeAsync(ClientWebSocket socket, string target, CancellationToken cancellationToken)
    {
        var (completed, result) = await TryInvokeAsync(socket, target, cancellationToken);
        if (!completed)
        {
            throw new InvalidOperationException("Hub invocation did not complete successfully.");
        }

        return result ?? string.Empty;
    }

    /// <summary>
    /// 调用 hub 方法并观察是否成功完成
    /// </summary>
    /// <remarks>
    /// 连接被中止、方法返回错误或连接关闭都记为未成功完成，不抛出。
    /// </remarks>
    /// <param name="socket">已握手的 WebSocket</param>
    /// <param name="target">方法名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功完成返回真与结果，否则返回假与空</returns>
    public static async Task<(bool Completed, string? Result)> TryInvokeAsync(ClientWebSocket socket, string target, CancellationToken cancellationToken)
    {
        var (completed, result, _) = await TryInvokeDetailedAsync(socket, target, cancellationToken);
        return (completed, result);
    }

    /// <summary>
    /// 调用 hub 方法并观察是否成功完成，附带错误帧文本
    /// </summary>
    /// <remarks>
    /// 连接被中止、方法返回错误或连接关闭都记为未成功完成，不抛出。
    /// </remarks>
    /// <param name="socket">已握手的 WebSocket</param>
    /// <param name="target">方法名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功完成返回真与结果，否则返回假与错误帧文本</returns>
    public static async Task<(bool Completed, string? Result, string? Error)> TryInvokeDetailedAsync(ClientWebSocket socket, string target, CancellationToken cancellationToken)
    {
        var invocationId = Guid.NewGuid().ToString("N");
        var invocation = "{\"type\":1,\"invocationId\":\"" + invocationId + "\",\"target\":\"" + target + "\",\"arguments\":[]}" + RecordSeparator;
        using var callTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        callTimeout.CancelAfter(s_callTimeout);
        await socket.SendAsync(Encoding.UTF8.GetBytes(invocation), WebSocketMessageType.Text, true, callTimeout.Token);
        try
        {
            while (true) // furion-wait-discipline-ignore: websocket read pump bounded by the 10s per-call deadline and close frame | 为何有界: 等待有显式上限与取消令牌，超时即失败
            {
                var text = await ReceiveTextAsync(socket, callTimeout.Token);
                if (string.IsNullOrEmpty(text))
                {
                    return (false, null, null);
                }

                foreach (var segment in text.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    using var document = JsonDocument.Parse(segment);
                    if (document.RootElement.TryGetProperty("type", out var type)
                        && type.GetInt32() == 3
                        && document.RootElement.TryGetProperty("invocationId", out var id)
                        && id.GetString() == invocationId)
                    {
                        var completed = document.RootElement.TryGetProperty("result", out var result);
                        var error = document.RootElement.TryGetProperty("error", out var errorElement) ? errorElement.GetString() : null;
                        return (completed, completed ? result.GetString() ?? string.Empty : null, error);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or JsonException or InvalidOperationException or ObjectDisposedException)
        {
            return (false, null, null);
        }
    }

    /// <summary>
    /// 接收一条完整 WebSocket 文本消息
    /// </summary>
    /// <param name="socket">WebSocket</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文本内容，收到关闭帧返回空串</returns>
    public static async Task<string> ReceiveTextAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        using var stream = new MemoryStream();
        using var receiveTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        receiveTimeout.CancelAfter(s_callTimeout);
        while (true) // furion-wait-discipline-ignore: websocket frame assembly loop bounded by the 10s receive deadline and close frame | 为何有界: 等待有显式上限与取消令牌，超时即失败
        {
            var result = await socket.ReceiveAsync(buffer, receiveTimeout.Token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return string.Empty;
            }

            stream.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                break;
            }
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// 关闭 WebSocket
    /// </summary>
    /// <param name="socket">WebSocket</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成处理的任务</returns>
    public static async Task CloseAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        if (socket.State is WebSocketState.Open)
        {
            using var closeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            closeTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "test", closeTimeout.Token);
            }
            catch (Exception)
            {
            }
        }
    }
}
