// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;

namespace Furion.Tests;

/// <summary>
/// SignalR hub 授权判断与调用前权限检查的测试
/// </summary>
/// <remarks>
/// 用只在测试里存在的 signalr-plugin 夹具做验证。
/// hub 的授权判断结果要与控制器保持一致。
/// 方法级权限在真正调用方法前检查。
/// </remarks>
public sealed class FurionSignalRAuthorizationTests
{
    /// <summary>
    /// SignalR 探针插件标识
    /// </summary>
    private const string PluginId = "signalr-plugin";

    /// <summary>
    /// 验证 hub 协商授权判定与控制器口径一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubAuthorization_NegotiateDecisionMatrix_MatchesControllerParity(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            await Assert.That(await NegotiateStatusAsync(client, "/furion/signalr-plugin/chat", null, cancellationToken)).IsEqualTo(HttpStatusCode.OK);

            await Assert.That(await NegotiateStatusAsync(client, "/furion/signalr-plugin/secure", null, cancellationToken)).IsEqualTo(HttpStatusCode.Unauthorized);
            await Assert.That(await NegotiateStatusAsync(client, "/furion/signalr-plugin/secure", "granted", cancellationToken)).IsEqualTo(HttpStatusCode.OK);

            await Assert.That(await NegotiateStatusAsync(client, "/furion/signalr-plugin/permission", null, cancellationToken)).IsEqualTo(HttpStatusCode.Unauthorized);
            await Assert.That(await NegotiateStatusAsync(client, "/furion/signalr-plugin/permission", "limited", cancellationToken)).IsEqualTo(HttpStatusCode.Forbidden);
            await Assert.That(await NegotiateStatusAsync(client, "/furion/signalr-plugin/permission", "granted", cancellationToken)).IsEqualTo(HttpStatusCode.OK);

            await Assert.That(await ControllerStatusAsync(client, "/furion/signalr-plugin/parity/ping", null, cancellationToken)).IsEqualTo(HttpStatusCode.Unauthorized);
            await Assert.That(await ControllerStatusAsync(client, "/furion/signalr-plugin/parity/ping", "limited", cancellationToken)).IsEqualTo(HttpStatusCode.Forbidden);
            await Assert.That(await ControllerStatusAsync(client, "/furion/signalr-plugin/parity/ping", "granted", cancellationToken)).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证宿主原生全局 hub 配置对插件 hub 逐项生效
    /// </summary>
    /// <remarks>
    /// 插件在自身容器内 AddSignalR，宿主原生 AddSignalR 配置并入插件可见全局 hub 选项。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostNativeGlobalHubOptions_AreVisibleToPluginHub(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, configureHost: static builder =>
            builder.Services.AddSignalR(options =>
            {
                options.MaximumReceiveMessageSize = 12345;
                options.EnableDetailedErrors = true;
                options.KeepAliveInterval = TimeSpan.FromSeconds(7);
            }), cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var token = await SignalRTestClient.NegotiateAsync(client, "/furion/signalr-plugin/options", cancellationToken);
            using var socket = await SignalRTestClient.ConnectAsync(client.BaseAddress!, "/furion/signalr-plugin/options", token, cancellationToken);
            await Assert.That(await SignalRTestClient.InvokeAsync(socket, "Config", cancellationToken)).IsEqualTo("12345|True|7000");
            await SignalRTestClient.CloseAsync(socket, cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证方法级权限在 hub 调用前生效，有权限时照常放行
    /// </summary>
    /// <remarks>
    /// 无方法权限时只让本次调用失败并回写错误帧，同连接随后调用仍成功。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HubInvocation_MethodPermission_DeniedBeforeInvoke_AndGrantedPasses(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
        try
        {
            var typeOnlyToken = await SignalRTestClient.NegotiateAsync(client, "/furion/signalr-plugin/permission", "granted", cancellationToken);
            using (var socket = await SignalRTestClient.ConnectAsync(client.BaseAddress!, "/furion/signalr-plugin/permission", typeOnlyToken, "granted", cancellationToken))
            {
                await Assert.That(await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken)).IsEqualTo("permission-pong");
                var (completed, _, error) = await SignalRTestClient.TryInvokeDetailedAsync(socket, "Secured", cancellationToken);
                await Assert.That(completed).IsFalse();
                await Assert.That(error).IsNotNull();
                await Assert.That(error).Contains("Secured");
                await Assert.That(error).Contains("signalr-plugin.signalr.invoke");
                await Assert.That(await SignalRTestClient.InvokeAsync(socket, "Ping", cancellationToken)).IsEqualTo("permission-pong");
                await SignalRTestClient.CloseAsync(socket, cancellationToken);
            }

            var invokeToken = await SignalRTestClient.NegotiateAsync(client, "/furion/signalr-plugin/permission", "invoke-granted", cancellationToken);
            using var grantedSocket = await SignalRTestClient.ConnectAsync(client.BaseAddress!, "/furion/signalr-plugin/permission", invokeToken, "invoke-granted", cancellationToken);
            await Assert.That(await SignalRTestClient.InvokeAsync(grantedSocket, "Secured", cancellationToken)).IsEqualTo("secured-pong");
            await SignalRTestClient.CloseAsync(grantedSocket, cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 限时等 hub 协商端点可达并返回状态码
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">hub 路径</param>
    /// <param name="bearerToken">Bearer 令牌，空表示匿名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>协商响应状态码</returns>
    private static async Task<HttpStatusCode> NegotiateStatusAsync(HttpClient client, string path, string? bearerToken, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path + "/negotiate?negotiateVersion=1");
            if (!string.IsNullOrEmpty(bearerToken))
            {
                request.Headers.Authorization = new("Bearer", bearerToken);
            }

            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                return response.StatusCode;
            }

            await Task.Delay(100, cancellationToken);
        }

        Assert.Fail("Hub negotiate endpoint did not become reachable.");
        return HttpStatusCode.NotFound;
    }

    /// <summary>
    /// 限时等控制器端点可达并返回状态码
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">控制器路径</param>
    /// <param name="bearerToken">Bearer 令牌，空表示匿名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>控制器响应状态码</returns>
    private static async Task<HttpStatusCode> ControllerStatusAsync(HttpClient client, string path, string? bearerToken, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (!string.IsNullOrEmpty(bearerToken))
            {
                request.Headers.Authorization = new("Bearer", bearerToken);
            }

            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                return response.StatusCode;
            }

            await Task.Delay(100, cancellationToken);
        }

        Assert.Fail("Controller endpoint did not become reachable.");
        return HttpStatusCode.NotFound;
    }
}
