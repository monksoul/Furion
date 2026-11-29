// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 跨插件同名 hub 不撞名的测试
/// </summary>
/// <remarks>
/// 两个结构相同的插件定义同名 hub 与同名路由。
/// 每个 hub 各落在自己的挂载位置，端点归属不乱。
/// 推送互不串台，卸载一个不影响另一个。
/// </remarks>
public sealed class FurionSignalRSameNameHubTests
{
    /// <summary>
    /// 第一插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// 第二插件标识
    /// </summary>
    private const string Plugin2Id = "signalr-plugin2";

    /// <summary>
    /// 两个同名 hub 插件各落自己的槽、互不覆盖，推送互不串台，卸载第二个不影响第一个
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SameNameHubPlugins_DoNotCollideOrCrossTalk(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartAsync(contentRoot, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await SignalRTestHost.InstallPluginAsync(app.Services, PluginId, cancellationToken);
            await SignalRTestHost.InstallPluginAsync(app.Services, Plugin2Id, cancellationToken);

            var firstRoutes = CollectPluginRoutes(app.Services, PluginId);
            var secondRoutes = CollectPluginRoutes(app.Services, Plugin2Id);
            await Assert.That(firstRoutes).Contains("/furion/signalr-plugin/chat");
            await Assert.That(firstRoutes).Contains("/furion/signalr-plugin/chat/negotiate");
            await Assert.That(secondRoutes).Contains("/furion/signalr-plugin2/chat");
            await Assert.That(secondRoutes).Contains("/furion/signalr-plugin2/chat/negotiate");
            await Assert.That(secondRoutes).DoesNotContain(static route => route.Contains("/signalr-plugin/", StringComparison.Ordinal));
            await Assert.That(firstRoutes).DoesNotContain(static route => route.Contains("/signalr-plugin2/", StringComparison.Ordinal));

            await using var first = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await using var second = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin2/chat");
            await SignalRHubClient.StartAsync(first, cancellationToken);
            await SignalRHubClient.StartAsync(second, cancellationToken);
            var firstPushes = SignalRHubClient.Collect(first);
            var secondPushes = SignalRHubClient.Collect(second);

            await Assert.That(await first.InvokeAsync<string>("Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");
            await Assert.That(await second.InvokeAsync<string>("Ping", cancellationToken)).IsEqualTo("pong:signalr-plugin2");

            await first.InvokeAsync("PushAll", "from-a", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(firstPushes, cancellationToken: cancellationToken)).IsEqualTo("from-a");
            await SignalRHubClient.AssertNoPushAsync(secondPushes, cancellationToken: cancellationToken);

            await second.InvokeAsync("PushAll", "from-b", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(secondPushes, cancellationToken: cancellationToken)).IsEqualTo("from-b");
            await SignalRHubClient.AssertNoPushAsync(firstPushes, cancellationToken: cancellationToken);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var secondAssembly = pluginHost.GetAssembly(Plugin2Id);
            await Assert.That(secondAssembly).IsNotNull();
            var secondContext = new WeakReference(AssemblyLoadContext.GetLoadContext(secondAssembly!)!);
            secondAssembly = null;

            await registry.UninstallAsync(Plugin2Id, null, cancellationToken);
            await Assert.That(CollectPluginRoutes(app.Services, Plugin2Id)).DoesNotContain(static route => route.Contains("/signalr-plugin2/", StringComparison.Ordinal));
            await Assert.That(CollectPluginRoutes(app.Services, PluginId)).Contains("/furion/signalr-plugin/chat");

            await Assert.That(await first.InvokeAsync<string>("Ping", cancellationToken)).StartsWith("pong:signalr-plugin:");

            await TestHelpers.WaitForUnloadAsync(secondContext, TimeSpan.FromSeconds(20), cancellationToken);
            await Assert.That(secondContext.IsAlive).IsFalse().Because("Uninstalling the second plugin must not leak its load context.");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 收集归属指定插件的 hub 路由模板
    /// </summary>
    /// <param name="services">宿主服务提供器</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>路由模板清单</returns>
    private static List<string> CollectPluginRoutes(IServiceProvider services, string pluginId)
    {
        var routes = new List<string>();
        foreach (var source in services.GetServices<EndpointDataSource>())
        {
            foreach (var endpoint in source.Endpoints)
            {
                if (endpoint is RouteEndpoint route
                    && route.RoutePattern.RawText is { } template
                    && endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { PluginId: var owner }
                    && owner == pluginId)
                {
                    routes.Add(template);
                }
            }
        }

        return routes;
    }
}
