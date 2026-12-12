// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// SignalR 活动连接卸载回收测试
/// </summary>
public sealed class FurionSignalRConnectionUnloadTests
{
    /// <summary>
    /// 测试插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// 验证卸载插件会断开 SignalR 连接并回收装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SignalR_Uninstall_DisconnectsConnectionWithoutResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: timeout.Token);
            var baseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app));
            await using var connection = SignalRHubClient.Create(
                baseAddress,
                $"/furion/{PluginId}/chat",
                transports: HttpTransportType.WebSockets);
            await connection.StartAsync(timeout.Token);
            await Assert.That(connection.State).IsEqualTo(HubConnectionState.Connected);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await registry.UninstallAsync(PluginId, null, timeout.Token);
            await TestWait.WaitUntilAsync(
                () => connection.State is HubConnectionState.Disconnected,
                TimeSpan.FromSeconds(10),
                timeout.Token);
            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), timeout.Token);

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The SignalR plugin load context must be collected after uninstall.");
            using var client = new HttpClient { BaseAddress = baseAddress };
            using var negotiate = await client.PostAsync($"/furion/{PluginId}/chat/negotiate?negotiateVersion=1", null, timeout.Token);
            await Assert.That(negotiate.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
