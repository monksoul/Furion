// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 请求服务提供器替换范围的测试
/// </summary>
/// <remarks>
/// 只有插件端点与插件前缀请求替换请求服务提供器，宿主请求保持原生语义。
/// </remarks>
public sealed class FurionRequestServicesModuleTests
{
    /// <summary>
    /// 验证宿主请求不被替换请求服务提供器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostRequest_KeepsNativeEnumerableSemantics(CancellationToken cancellationToken)
    {
        using var app = TestHelpers.CreateApp(configureServices: static services =>
        {
            services.AddSingleton<RequestServicesProbe>();
            services.AddSingleton<RequestServicesProbe>();
        });
        app.App.MapGet("/native-request-services", static (HttpContext context) =>
        {
            var count = context.RequestServices.GetServices<RequestServicesProbe>().Count();
            return context.RequestServices.GetType().FullName + "|" + count;
        });
        app.App.MapGet("/furion/demo-probe/middleware-probe", static (HttpContext context) =>
            context.RequestServices.GetType().FullName ?? "unknown");
        var table = app.App.Services.GetRequiredService<FurionPluginPipelineTable>();
        table.Set("demo-probe", FurionPluginMountSlot.Plugin, FurionDefaults.RoutePrefix, []);
        await app.StartAsync(cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.App.Urls.First();

        var hostResponse = await client.GetStringAsync(url + "/native-request-services", cancellationToken);
        var pluginResponse = await client.GetStringAsync(url + "/furion/demo-probe/middleware-probe", cancellationToken);

        await Assert.That(hostResponse).DoesNotContain(typeof(FurionRequestServiceProvider).FullName!)
            .Because("a host request must keep the native RequestServices provider.");
        await Assert.That(hostResponse).Contains("2");
        await Assert.That(pluginResponse).IsEqualTo(typeof(FurionPluginServiceScope).FullName!)
            .Because("a request under a plugin prefix must expose a plugin-aware provider instead of the native host provider.");
    }

    /// <summary>
    /// 验证请求内可以执行缓存清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RunExclusive_FromRequest_RunsCleanup(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var activity = new FurionHostRequestActivity();
        await activity.EnterAsync(cancellationToken);
        activity.BeginRequest();
        try
        {
            var executed = false;
            var result = activity.RunExclusive(() => executed = true);
            await Assert.That(result).IsTrue();
            await Assert.That(executed).IsTrue();
        }
        finally
        {
            activity.Exit();
        }
    }

    /// <summary>
    /// 验证清理期间进入请求时异步等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnterAsync_DuringCacheEviction_WaitsAsynchronously(CancellationToken cancellationToken)
    {
        var activity = new FurionHostRequestActivity();
        var cleared = false;
        await activity.EnterAsync(cancellationToken);
        activity.BeginRequest();
        var firstExited = false;
        var queuedEntered = false;
        Task? eviction = null;
        Task? queued = null;
        try
        {
            using (ExecutionContext.SuppressFlow())
            {
                eviction = Task.Run(() => activity.RunExclusive(() => cleared = true), cancellationToken);
            }

            var deadline = Environment.TickCount64 + 5000;
            while (!activity.IsEvicting && Environment.TickCount64 < deadline)
            {
                await Task.Delay(5, cancellationToken);
            }

            await Assert.That(activity.IsEvicting).IsTrue();
            queued = activity.EnterAsync(cancellationToken).AsTask();
            await Assert.That(queued.IsCompleted).IsFalse();

            activity.Exit();
            firstExited = true;
            await eviction.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            await queued.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
            queuedEntered = true;

            await Assert.That(cleared).IsTrue();
        }
        finally
        {
            if (!firstExited)
            {
                activity.Exit();
            }

            if (queuedEntered)
            {
                activity.Exit();
            }
        }
    }

    /// <summary>
    /// 验证管理请求卸载后清理缓存、回收上下文并删除目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_FromHttpRequest_ReclaimsLoadContext(CancellationToken cancellationToken)
    {
        using var app = TestHelpers.CreateApp(configure: static options =>
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn);
        app.App.MapPost("/test/uninstall/{pluginId}", async (string pluginId, IFurionPluginRegistry registry, CancellationToken token) =>
        {
            await registry.UninstallAsync(pluginId, null, token);
            return Results.Ok();
        });
        await app.StartAsync(cancellationToken: cancellationToken);

        await using (var package = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken))
        {
            await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        }

        var installPath = app.Registry.Find(FurionViewsPluginTestHost.PluginId)!.InstallPath;
        var weak = FurionViewsPluginTestHost.CaptureLoadContext(app.RuntimeHost, FurionViewsPluginTestHost.PluginId);
        using var client = new HttpClient { BaseAddress = new Uri(app.App.Urls.First()) };
        using var response = await client.PostAsync("/test/uninstall/" + FurionViewsPluginTestHost.PluginId, null, cancellationToken);
        await Assert.That(response.IsSuccessStatusCode).IsTrue();

        var deadline = Environment.TickCount64 + 30000;
        while (weak.IsAlive && Environment.TickCount64 < deadline)
        {
            await Task.Delay(200, cancellationToken);
        }

        await Assert.That(weak.IsAlive).IsFalse()
            .Because("the uninstall request must not be counted as an un-drained request.");
        await Assert.That(app.Registry.PendingRestarts)
            .DoesNotContain(static restart => restart.PluginId == FurionViewsPluginTestHost.PluginId);
        while (Directory.Exists(installPath) && Environment.TickCount64 < deadline)
        {
            await Task.Delay(200, cancellationToken);
        }

        await Assert.That(Directory.Exists(installPath)).IsFalse();
    }

    /// <summary>
    /// 请求服务枚举探针
    /// </summary>
    private sealed class RequestServicesProbe;
}
