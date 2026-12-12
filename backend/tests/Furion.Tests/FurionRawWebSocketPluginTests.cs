// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Net;
using System.Net.WebSockets;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件原生 WebSocket 端点测试
/// </summary>
public sealed class FurionRawWebSocketPluginTests
{
    /// <summary>
    /// 测试插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// 验证插件 WebSocket 端点回显文本消息
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RawWebSocket_EchoesTextMessage(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: timeout.Token);
            var baseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app));
            var socketAddress = new UriBuilder(baseAddress)
            {
                Scheme = baseAddress.Scheme == Uri.UriSchemeHttps ? "wss" : "ws"
            }.Uri;
            using var socket = new ClientWebSocket();

            await socket.ConnectAsync(new Uri(socketAddress, $"/furion/{PluginId}/ws"), timeout.Token);
            await socket.SendAsync(Encoding.UTF8.GetBytes("raw-websocket-echo"), WebSocketMessageType.Text, true, timeout.Token);

            var buffer = new byte[256];
            var result = await socket.ReceiveAsync(buffer, timeout.Token);

            await Assert.That(result.MessageType).IsEqualTo(WebSocketMessageType.Text);
            await Assert.That(Encoding.UTF8.GetString(buffer, 0, result.Count)).IsEqualTo("raw-websocket-echo");
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证非 WebSocket 请求返回 400
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RawWebSocket_NonWebSocketRequest_ReturnsBadRequest(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: timeout.Token);
            using var client = new HttpClient
            {
                BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app))
            };

            using var response = await client.GetAsync($"/furion/{PluginId}/ws", timeout.Token);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证卸载插件会中止 WebSocket 连接并回收装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RawWebSocket_Uninstall_AbortsConnectionWithoutResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: timeout.Token);
            var baseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app));
            var socketAddress = new UriBuilder(baseAddress)
            {
                Scheme = baseAddress.Scheme == Uri.UriSchemeHttps ? "wss" : "ws"
            }.Uri;
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri(socketAddress, $"/furion/{PluginId}/ws"), timeout.Token);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await registry.UninstallAsync(PluginId, null, timeout.Token);
            var buffer = new byte[64];
            try
            {
                await socket.ReceiveAsync(buffer, timeout.Token);
            }
            catch (WebSocketException)
            {
            }
            catch (IOException)
            {
            }

            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), timeout.Token);

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The raw WebSocket plugin load context must be collected after uninstall.");
            using var client = new HttpClient { BaseAddress = baseAddress };
            using var removed = await client.GetAsync($"/furion/{PluginId}/ws", timeout.Token);
            await Assert.That(removed.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
