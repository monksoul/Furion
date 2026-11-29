// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件互调命名客户端的测试集合
/// </summary>
/// <remarks>
/// 互调请求带调用方标识、租户与签名头，跨主机重定向时这些自定义头不会像 Authorization 那样被剥离。
/// 客户端因此不接受自动重定向，3xx 原样交给调用方处理。
/// </remarks>
public sealed class FurionPluginCallHttpClientTests
{
    /// <summary>
    /// 验证互调命名客户端不跟随重定向
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NamedClient_DoesNotFollowRedirects(CancellationToken cancellationToken)
    {
        using var server = await RedirectServer.StartAsync(cancellationToken);
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        await using var app = builder.Build();
        var factory = app.Services.GetRequiredService<IHttpClientFactory>();
        using var client = factory.CreateClient(FurionDefaults.PluginEndpointClientName);

        using var response = await client.GetAsync(server.RedirectUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Found);
        await Assert.That(response.Headers.Location?.ToString()).IsEqualTo("http://127.0.0.1:1/next");
    }

    /// <summary>
    /// 只回一次 302 的最小回环服务器
    /// </summary>
    /// <remarks>
    /// 重定向目标指向不可连接的端口，客户端若跟随重定向会抛连接异常，据此可确认没有跟随。
    /// </remarks>
    private sealed class RedirectServer : IDisposable
    {
        /// <summary>
        /// 监听器
        /// </summary>
        private readonly TcpListener _listener;

        /// <summary>
        /// 初始化回环服务器
        /// </summary>
        /// <param name="listener">已启动的监听器</param>
        private RedirectServer(TcpListener listener)
        {
            _listener = listener;
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            RedirectUrl = $"http://127.0.0.1:{endpoint.Port}/start";
        }

        /// <summary>
        /// 触发重定向的地址
        /// </summary>
        public string RedirectUrl { get; }

        /// <summary>
        /// 启动只应答一次的回环服务器
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>已启动的服务器</returns>
        public static async Task<RedirectServer> StartAsync(CancellationToken cancellationToken)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var server = new RedirectServer(listener);
            _ = server.ServeOnceAsync(cancellationToken);
            await Task.Yield();
            return server;
        }

        /// <inheritdoc />
        public void Dispose() => _listener.Stop();

        /// <summary>
        /// 接受一次连接并回 302
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>完成的任务</returns>
        private async Task ServeOnceAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                await using var stream = client.GetStream();
                var buffer = new byte[1024];
                _ = await stream.ReadAsync(buffer, cancellationToken);
                var response = "HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:1/next\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response), cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException)
            {
            }
        }
    }
}
