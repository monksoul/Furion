// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Furion.Tests;

/// <summary>
/// SignalR 服务端推送与分组真实连接测试
/// </summary>
/// <remarks>
/// 用官方客户端建立真实连接，断言客户端真实收到推送。
/// </remarks>
public sealed class FurionSignalRPushTests
{
    /// <summary>
    /// SignalR 探针插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// 插件内注入 IHubContext 向全部连接推送，两个客户端都真实收到
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubContextPush_IsDeliveredToAllRealConnections(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var first = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await using var second = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(first, cancellationToken);
            await SignalRHubClient.StartAsync(second, cancellationToken);
            var firstPushes = SignalRHubClient.Collect(first);
            var secondPushes = SignalRHubClient.Collect(second);

            await first.InvokeAsync("PushAll", "context-all", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(firstPushes, cancellationToken: cancellationToken)).IsEqualTo("context-all");
            await Assert.That(await SignalRHubClient.ReadAsync(secondPushes, cancellationToken: cancellationToken)).IsEqualTo("context-all");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 调用方、其他连接与按连接标识寻址命中正确连接
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubCallerOthersAndClientId_TargetCorrectConnections(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var first = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await using var second = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(first, cancellationToken);
            await SignalRHubClient.StartAsync(second, cancellationToken);
            var firstPushes = SignalRHubClient.Collect(first);
            var secondPushes = SignalRHubClient.Collect(second);
            var secondConnectionId = second.ConnectionId;
            await Assert.That(secondConnectionId).IsNotNull();

            await first.InvokeAsync("PushCaller", "c1", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(firstPushes, cancellationToken: cancellationToken)).IsEqualTo("caller:c1");
            await SignalRHubClient.AssertNoPushAsync(secondPushes, cancellationToken: cancellationToken);

            await first.InvokeAsync("PushOthers", "o1", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(secondPushes, cancellationToken: cancellationToken)).IsEqualTo("others:o1");
            await SignalRHubClient.AssertNoPushAsync(firstPushes, cancellationToken: cancellationToken);

            await first.InvokeAsync("PushClient", secondConnectionId, "targeted", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(secondPushes, cancellationToken: cancellationToken)).IsEqualTo("targeted");
            await SignalRHubClient.AssertNoPushAsync(firstPushes, cancellationToken: cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 组广播只到组内成员，移出组后不再收到
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GroupBroadcast_ReachesOnlyGroupMembers(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var member = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await using var outsider = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(member, cancellationToken);
            await SignalRHubClient.StartAsync(outsider, cancellationToken);
            var memberPushes = SignalRHubClient.Collect(member);
            var outsiderPushes = SignalRHubClient.Collect(outsider);

            await member.InvokeAsync("JoinGroup", "g1", cancellationToken);
            await outsider.InvokeAsync("JoinGroup", "g2", cancellationToken);

            await member.InvokeAsync("PushGroup", "g1", "to-g1", cancellationToken);
            await Assert.That(await SignalRHubClient.ReadAsync(memberPushes, cancellationToken: cancellationToken)).IsEqualTo("to-g1");
            await SignalRHubClient.AssertNoPushAsync(outsiderPushes, cancellationToken: cancellationToken);

            await member.InvokeAsync("LeaveGroup", "g1", cancellationToken);
            await member.InvokeAsync("PushGroup", "g1", "after-leave", cancellationToken);
            await SignalRHubClient.AssertNoPushAsync(memberPushes, cancellationToken: cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 插件后台任务在 hub 调用栈之外推送也真实送达
    /// </summary>
    /// <remarks>
    /// 入队发生在 hub 调用内，实际发送发生在插件激活时启动的后台任务里，客户端在无任何新调用时收到。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BackgroundTaskPush_IsDeliveredOutsideHubCallStack(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var pushes = SignalRHubClient.Collect(connection);

            await Assert.That(await connection.InvokeAsync<bool>("EnqueueBackground", "bg-1", cancellationToken)).IsTrue();
            await Assert.That(await SignalRHubClient.ReadAsync(pushes, cancellationToken: cancellationToken)).IsEqualTo("background:bg-1");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// hub 生命周期管理器由插件容器提供且与 IHubContext 同源，容器解析出的管理器直接持有活动连接
    /// </summary>
    /// <remarks>
    /// 容器解析出的 hub 上下文与管理器为同一实例。
    /// 这个管理器直接发送能到达真实连接，插件内 hub 上下文推送同样到达这条连接。
    /// 说明承载连接的调度器与推送管理器同源。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubLifetimeManager_IsProvidedByPluginContainer_AndHoldsTheLiveConnection(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await using var connection = SignalRHubClient.Create(client.BaseAddress!, "/furion/signalr-plugin/chat");
            await SignalRHubClient.StartAsync(connection, cancellationToken);
            var pushes = SignalRHubClient.Collect(connection);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var assembly = pluginHost.GetAssembly(PluginId);
            await Assert.That(assembly).IsNotNull();
            var hubType = assembly!.GetType("Furion.Tests.SignalRPlugin.SpikeHub");
            await Assert.That(hubType).IsNotNull();

            var provider = app.Services.GetRequiredService<FurionDynamicServiceRegistry>().GetPluginProvider(PluginId);
            var lifetimeManagerType = typeof(HubLifetimeManager<>).MakeGenericType(hubType!);
            var contextType = typeof(IHubContext<>).MakeGenericType(hubType!);

            var lifetimeManager = provider.GetRequiredService(lifetimeManagerType);
            await Assert.That(provider.GetRequiredService(lifetimeManagerType)).IsSameReferenceAs(lifetimeManager);

            var context = provider.GetRequiredService(contextType);
            var field = context.GetType().GetField("_lifetimeManager", BindingFlags.Instance | BindingFlags.NonPublic);
            await Assert.That(field).IsNotNull();
            await Assert.That(field!.GetValue(context)).IsSameReferenceAs(lifetimeManager);

            var sendAll = lifetimeManagerType.GetMethod("SendAllAsync");
            await Assert.That(sendAll).IsNotNull();
            var sendTask = (Task)sendAll!.Invoke(lifetimeManager, [SignalRHubClient.ReceiveTarget, new object?[] { "direct-lifetime-manager" }, cancellationToken])!;
            await sendTask;
            await Assert.That(await SignalRHubClient.ReadAsync(pushes, cancellationToken: cancellationToken)).IsEqualTo("direct-lifetime-manager");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
