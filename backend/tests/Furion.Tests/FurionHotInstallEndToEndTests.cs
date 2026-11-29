// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.AspNetCore.SignalR.Client;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 运行期热安装端到端测试
/// </summary>
/// <remarks>
/// 在已经启动的真实宿主上不重启安装插件，验证服务、中间件、端点、后台服务立即生效，卸载后端点消失。
/// </remarks>
public sealed class FurionHotInstallEndToEndTests
{
    /// <summary>
    /// 运行中的宿主不重启安装插件，四类能力立即生效，卸载后立即失效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HotInstall_OnRunningHost_AllSurfacesWorkWithoutRestart(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.AddFurion(options =>
        {
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            options.Modules.LogOrderEnabled = false;
        });
        using var app = builder.Build();
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        var baseUrl = app.Urls.First();
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await PackStagingAsync(cancellationToken: cancellationToken);
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            var installedRecord = registry.FindActive("hot-demo");
            await Assert.That(installedRecord?.State).IsEqualTo(FurionPluginState.Enabled).Because($"install left the plugin in state '{installedRecord?.State}' with failure '{installedRecord?.Failure}'.");

            using var client = new HttpClient();
            var infoUrl = baseUrl + "/furion/hot-demo/info";

            await Assert.That(await GetStringWhenReadyAsync(client, baseUrl + "/furion/hot-demo/declared", cancellationToken)).IsEqualTo("declared-text");
            var securedController = await client.GetAsync(baseUrl + "/furion/hot-demo/Hot/secure", cancellationToken);
            await Assert.That(securedController.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            await Assert.That(await GetStringWhenReadyAsync(client, infoUrl, cancellationToken)).IsEqualTo("hot-service");

            await Assert.That(await GetStringWhenReadyAsync(client, baseUrl + "/furion/hot-demo/background", cancellationToken)).IsEqualTo("ran");

            var info = await client.GetAsync(infoUrl, cancellationToken);
            await Assert.That(info.Headers.GetValues("X-Hot").Single()).IsEqualTo("1");

            await Assert.That(await GetJsonWhenReadyAsync<string>(client, baseUrl + "/furion/hot-demo/described", cancellationToken)).IsEqualTo("hot-service");
            await Assert.That((await client.GetStringAsync(baseUrl + "/furion/hot-demo/hot-asset.txt", cancellationToken)).Trim()).IsEqualTo("hot-asset-body");
            await Assert.That(await GetStringWhenReadyAsync(client, baseUrl + "/furion/hot-demo/Hot/ping", cancellationToken)).IsEqualTo("hot-pong");
            await Assert.That(await client.GetStringAsync(baseUrl + "/furion/hot-demo/Hot/service", cancellationToken)).IsEqualTo("hot-service");
            await Assert.That(await GetStringWhenReadyAsync(client, baseUrl + "/furion/hot-demo/Hot/view", cancellationToken)).Contains("hot-view-body");

            await using var hub = new HubConnectionBuilder()
                .WithUrl(baseUrl + "/furion/hot-demo/hub")
                .Build();
            await hub.StartAsync(cancellationToken);
            await Assert.That(await hub.InvokeAsync<string>("Ping", cancellationToken)).IsEqualTo("hub-pong");
            await hub.StopAsync(cancellationToken);

            var record = registry.Find("hot-demo");
            await Assert.That(record).IsNotNull();
            await Assert.That(record.Manifest.Endpoints).Count().IsEqualTo(3);
            await Assert.That(record.Manifest.Endpoints.Single(endpoint => endpoint.Path == "/secured").Permission).IsEqualTo("hot-demo.home.view");

            using var anonymous = await client.GetAsync(baseUrl + "/furion/hot-demo/secured", cancellationToken);
            await Assert.That((int)anonymous.StatusCode).IsEqualTo(401);
            await registry.UninstallAsync("hot-demo", null, cancellationToken);
            var gone = await client.GetAsync(infoUrl, cancellationToken);
            await Assert.That(gone.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            var controllerGone = await client.GetAsync(baseUrl + "/furion/hot-demo/Hot/ping", cancellationToken);
            await Assert.That(controllerGone.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            var viewGone = await client.GetAsync(baseUrl + "/furion/hot-demo/Hot/view", cancellationToken);
            await Assert.That(viewGone.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            var hubGone = await client.PostAsync(baseUrl + "/furion/hot-demo/hub/negotiate?negotiateVersion=1", content: null, cancellationToken);
            await Assert.That(hubGone.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 轮询直到端点就绪，返回响应正文
    /// </summary>
    /// <remarks>
    /// 路由变更令牌可能在安装返回后才完成重建，在限定时间内重试 404。
    /// </remarks>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>端点响应正文</returns>
    /// <exception cref="InvalidOperationException">限定时间内端点一直未就绪时抛出</exception>
    private static async Task<string> GetStringWhenReadyAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var response = await client.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                await Task.Delay(100, cancellationToken);
                continue;
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        throw new InvalidOperationException("The hot-install endpoint did not become ready in time.");
    }

    /// <summary>
    /// 轮询直到端点就绪，按 JSON 反序列化返回结果
    /// </summary>
    /// <remarks>
    /// 路由变更令牌可能在安装返回后才完成重建，在限定时间内重试 404。
    /// </remarks>
    /// <typeparam name="T">JSON 结果类型</typeparam>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>反序列化后的结果</returns>
    /// <exception cref="InvalidOperationException">限定时间内端点一直未就绪时抛出</exception>
    private static async Task<T?> GetJsonWhenReadyAsync<T>(HttpClient client, string url, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var response = await client.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                await Task.Delay(100, cancellationToken);
                continue;
            }

            if (typeof(T) == typeof(string))
            {
                return (T)(object)await response.Content.ReadAsStringAsync(cancellationToken);
            }

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
        }

        throw new InvalidOperationException("The hot-install endpoint did not become ready in time.");
    }

    /// <summary>
    /// 把暂存的热安装插件目录用真实打包器打成插件包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    private static Task<MemoryStream> PackStagingAsync(CancellationToken cancellationToken)
        => TestHelpers.PackStagingAsync("hot-install-demo", cancellationToken: cancellationToken);
}
