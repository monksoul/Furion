// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using System.Globalization;
using System.Threading.Channels;

namespace Furion.Tests;

/// <summary>
/// SignalR 流式与传输真实连接测试
/// </summary>
/// <remarks>
/// 服务端流与客户端流按协议真实收发，逐种传输都真实送达推送。
/// </remarks>
public sealed class FurionSignalRStreamingTransportTests
{
    /// <summary>
    /// SignalR 探针插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// hub 路径
    /// </summary>
    private const string HubPath = "/furion/signalr-plugin/chat";

    /// <summary>
    /// 验证服务端流按顺序完整送达
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ServerStreaming_DeliversAllItemsInOrder(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, HubPath);
            await SignalRHubClient.StartAsync(connection, cancellationToken);

            var items = new List<string>();
            await foreach (var item in connection.StreamAsync<string>("Stream", cancellationToken))
            {
                items.Add(item);
            }

            await Assert.That(items).IsEquivalentTo(new[] { "item-0", "item-1", "item-2" }, CollectionOrdering.Matching);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证客户端流绑定到 <see cref="ChannelReader{T}" /> 并返回调用结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClientStreaming_BindsChannelReaderAndReturnsResult(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, HubPath);
            await SignalRHubClient.StartAsync(connection, cancellationToken);

            var channel = Channel.CreateUnbounded<string>();
            for (var index = 0; index < 4; index++)
            {
                await Assert.That(channel.Writer.TryWrite("client-item-" + index)).IsTrue();
            }

            channel.Writer.TryComplete();
            await Assert.That(await connection.InvokeAsync<string>("Count", channel.Reader, cancellationToken)).IsEqualTo("count=4");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证每种传输都能建立连接并真实收到推送
    /// </summary>
    /// <param name="transport">传输类型</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments(HttpTransportType.WebSockets)]
    [Arguments(HttpTransportType.ServerSentEvents)]
    [Arguments(HttpTransportType.LongPolling)]
    public async Task Push_IsDeliveredOverEachTransport(HttpTransportType transport, CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, HubPath, transports: transport);
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var pushes = SignalRHubClient.Collect(connection);

            await connection.InvokeAsync("PushAll", "transport-" + transport, cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(pushes, cancellationToken: cancellationToken)).IsEqualTo("transport-" + transport);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证 MessagePack 协议下推送仍真实送达
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MessagePackProtocol_DeliversPush(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.CreateMessagePack(client.BaseAddress!, HubPath);
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var pushes = SignalRHubClient.Collect(connection);

            await connection.InvokeAsync("PushAll", "messagepack-push", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(pushes, cancellationToken: cancellationToken)).IsEqualTo("messagepack-push");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证单连接与并发调用全部成功并记录吞吐基线
    /// </summary>
    /// <remarks>
    /// 只记录数字并断言全部调用成功，不以机器速度判定成败。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Throughput_RecordsSingleConnectionAndConcurrentConnectionBaseline(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, HubPath);
            await SignalRHubClient.StartAsync(connection, cancellationToken);

            const int iterations = 500;
            var watch = Stopwatch.StartNew();
            for (var index = 0; index < iterations; index++)
            {
                _ = await connection.InvokeAsync<string>("Ping", cancellationToken);
            }

            watch.Stop();
            var perSecond = iterations / watch.Elapsed.TotalSeconds;
            TestContext.Current!.Output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[signalr.throughput] single-connection messages={iterations} elapsedMs={watch.Elapsed.TotalMilliseconds:F1} messagesPerSecond={perSecond:F0}"));

            const int concurrentConnections = 16;
            var concurrentWatch = Stopwatch.StartNew();
            var tasks = new List<Task>(concurrentConnections);
            for (var index = 0; index < concurrentConnections; index++)
            {
                tasks.Add(Task.Run(async () =>
                {
                    await using var concurrent = SignalRHubClient.Create(client.BaseAddress!, HubPath);
                    await SignalRHubClient.StartAsync(concurrent, cancellationToken);
                    await Assert.That(await concurrent.InvokeAsync<string>("Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");
                }, cancellationToken));
            }

            await Task.WhenAll(tasks);
            concurrentWatch.Stop();
            TestContext.Current!.Output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[signalr.throughput] concurrent-connections connections={concurrentConnections} elapsedMs={concurrentWatch.Elapsed.TotalMilliseconds:F1}"));
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
