// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// SignalR 探针测试
/// </summary>
/// <remarks>
/// 用只在测试里存在的 signalr-plugin 夹具做验证。
/// 检查 hub 端点前缀、插件容器里的实例解析、授权判断与卸载后的容器回收。
/// 只覆盖测试夹具，生产不接入 SignalR。
/// </remarks>
public sealed class FurionSignalRSpikeTests
{
    /// <summary>
    /// SignalR 探针插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// 验证 hub 端点前缀、插件容器实例解析、授权口径与卸载装载上下文回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SignalRSpike_ReportsEndpointInstanceAuthorizationAndUnloadFacts(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            var routes = CollectPluginRoutes(app.Services, PluginId);
            TestContext.Current!.Output.WriteLine("[spike.a] plugin routes: " + string.Join(", ", routes.Select(static route => route.Template)));
            await Assert.That(routes).Contains(static route => route.Template == "/furion/signalr-plugin/chat");
            await Assert.That(routes).Contains(static route => route.Template == "/furion/signalr-plugin/secure");
            await Assert.That(routes).Contains(static route => route.Template == "/furion/signalr-plugin/permission");
            await Assert.That(routes).All(route => route.HasPluginMetadata);

            var rootNegotiate = await client.PostAsync("/chat/negotiate?negotiateVersion=1", null, cancellationToken);
            await Assert.That(rootNegotiate.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            TestContext.Current!.Output.WriteLine("[spike.a] root hub negotiate status: " + (int)rootNegotiate.StatusCode);

            var openNegotiate = await client.PostAsync("/furion/signalr-plugin/chat/negotiate?negotiateVersion=1", null, cancellationToken);
            var secureNegotiate = await client.PostAsync("/furion/signalr-plugin/secure/negotiate?negotiateVersion=1", null, cancellationToken);
            var permissionNegotiate = await client.PostAsync("/furion/signalr-plugin/permission/negotiate?negotiateVersion=1", null, cancellationToken);
            TestContext.Current!.Output.WriteLine($"[spike.c] open={(int)openNegotiate.StatusCode} secure={(int)secureNegotiate.StatusCode} permission={(int)permissionNegotiate.StatusCode}");
            await Assert.That(openNegotiate.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(secureNegotiate.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            var connectionToken = await SignalRTestClient.NegotiateAsync(client, "/furion/signalr-plugin/chat", cancellationToken);
            using var socket = await SignalRTestClient.ConnectAsync(client.BaseAddress!, "/furion/signalr-plugin/chat", connectionToken, cancellationToken);
            var ping = await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken);
            var pingAgain = await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken);
            TestContext.Current!.Output.WriteLine("[spike.b] hub Ping result: " + ping);
            TestContext.Current!.Output.WriteLine("[spike.b] hub Ping again: " + pingAgain);
            TestContext.Current!.Output.WriteLine("[spike.b] per-connection single scoped instance: " + string.Equals(ping, pingAgain, StringComparison.Ordinal));
            await Assert.That(ping).StartsWith("pong:signalr-plugin:");
            await Assert.That(pingAgain).StartsWith("pong:signalr-plugin:");

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var assembly = pluginHost.GetAssembly(PluginId);
            await Assert.That(assembly).IsNotNull();
            var weakContext = new WeakReference(AssemblyLoadContext.GetLoadContext(assembly!)!);
            assembly = null;

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            var afterUninstallNegotiate = await client.PostAsync("/furion/signalr-plugin/chat/negotiate?negotiateVersion=1", null, cancellationToken);
            TestContext.Current!.Output.WriteLine("[spike.d] negotiate after uninstall: " + (int)afterUninstallNegotiate.StatusCode);
            await Assert.That(afterUninstallNegotiate.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            var pinnedWhileOpen = await IsAliveAfterAsync(weakContext, TimeSpan.FromSeconds(6), cancellationToken);
            var pendingLedger = app.Services.GetRequiredService<FurionPendingLedger>();
            var pendingWhileOpen = pendingLedger.GetRestarts().Any(static restart => restart.PluginId == PluginId);
            TestContext.Current!.Output.WriteLine($"[spike.d] while connection open: alive={pinnedWhileOpen} pendingRestart={pendingWhileOpen}");

            using var drainProbe = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            drainProbe.CancelAfter(TimeSpan.FromSeconds(3));
            string drainResult;
            try
            {
                var received = await SignalRTestClient.ReceiveTextAsync(socket, drainProbe.Token);
                drainResult = string.IsNullOrEmpty(received) ? "server-closed" : "data:" + received.Replace(SignalRTestClient.RecordSeparator.ToString(), "|");
            }
            catch (OperationCanceledException)
            {
                drainResult = "no-close-frame-within-3s";
            }
            catch (Exception exception)
            {
                drainResult = exception.GetType().Name;
            }

            TestContext.Current!.Output.WriteLine($"[spike.d] after uninstall socket={socket.State} drain={drainResult}");

            await SignalRTestClient.CloseAsync(socket, cancellationToken);
            var collectedAfterClose = await WaitForCollectionAsync(weakContext, TimeSpan.FromSeconds(20), cancellationToken);
            var pendingAfterClose = pendingLedger.GetRestarts().Any(static restart => restart.PluginId == PluginId);
            TestContext.Current!.Output.WriteLine($"[spike.d] after connection closed: collected={collectedAfterClose} pendingRestart={pendingAfterClose}");

            await Assert.That(collectedAfterClose).IsTrue().Because("The plugin load context must be reclaimed after the uninstalled hub connection is closed.");
            await Assert.That(pendingAfterClose).IsFalse().Because("A reclaimed plugin must not remain in the pending-restart ledger.");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 收集归属指定插件的端点路由
    /// </summary>
    /// <param name="services">宿主服务提供器</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件端点摘要</returns>
    private static List<(string Template, bool HasPluginMetadata)> CollectPluginRoutes(IServiceProvider services, string pluginId)
    {
        var routes = new List<(string, bool)>();
        foreach (var source in services.GetServices<EndpointDataSource>())
        {
            foreach (var endpoint in source.Endpoints)
            {
                if (endpoint is RouteEndpoint route
                    && route.RoutePattern.RawText is { } template
                    && endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { PluginId: var owner }
                    && owner == pluginId)
                {
                    routes.Add((template, true));
                }
            }
        }

        return routes;
    }

    /// <summary>
    /// 在限时后判断弱引用目标是否仍存活
    /// </summary>
    /// <param name="weakContext">装载上下文弱引用</param>
    /// <param name="duration">等待时长</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>仍存活返回真</returns>
    private static async Task<bool> IsAliveAfterAsync(WeakReference weakContext, TimeSpan duration, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + duration;
        while (DateTimeOffset.UtcNow < deadline && weakContext.IsAlive)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await Task.Delay(200, cancellationToken);
        }

        return weakContext.IsAlive;
    }

    /// <summary>
    /// 在限时内等待弱引用目标被回收
    /// </summary>
    /// <param name="weakContext">装载上下文弱引用</param>
    /// <param name="timeout">超时</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>被回收返回真</returns>
    private static async Task<bool> WaitForCollectionAsync(WeakReference weakContext, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!weakContext.IsAlive)
            {
                return true;
            }

            await Task.Delay(200, cancellationToken);
        }

        return !weakContext.IsAlive;
    }
}
