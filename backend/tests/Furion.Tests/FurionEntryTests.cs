// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// Furion 全局入口测试
/// </summary>
/// <remarks>
/// 入口指 AddFurion、UseFurion 与 FurionApp 这类宿主启动位置。
/// 大脑指随宿主进程启动的插件运行时，它的分发面把请求转给插件。
/// 覆盖标识解析、两个生命周期阶段的装配、优雅停机与自重启。
/// 部分用例绑定本机端口与进程级静态状态，归入串行资源集合。
/// </remarks>
public sealed class FurionEntryTests
{
    /// <summary>
    /// 验证构建后大脑与演示插件标识均可解析
    /// </summary>
    [Test]
    public async Task BuildApp_ResolvesBrainAndDemoPlugins()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var brain = app.Services.GetRequiredService<IFurionPluginIdentityProvider>().Get(FurionDefaults.BrainId);
        await Assert.That(brain.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(brain.IsInstalled).IsTrue();

        var demo = app.Services.GetRequiredService<IFurionPluginIdentityProvider>().Get("demo");
        await Assert.That(demo.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证空插件标识抛出参数异常
    /// </summary>
    [Test]
    public async Task Plugin_BlankId_ThrowsArgumentException()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var exception = (await Assert.That(() => app.Services.GetRequiredService<IFurionPluginIdentityProvider>().Get(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证空参数创建宿主
    /// </summary>
    [Test]
    public async Task CreateApp_WithoutArgs_BuildsSuccessfully()
    {
        using var app = FurionApp.CreateApp(new WebApplicationOptions());

        await Assert.That(app.Services.GetRequiredService<IFurionPluginRegistry>()).IsNotNull();
    }

    /// <summary>
    /// 验证创建宿主并应用配置
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateApp_AppliesOptionsAndServes(CancellationToken cancellationToken)
    {
        using var app = FurionApp.CreateApp(new WebApplicationOptions { Args = ["--urls", "http://127.0.0.1:0"] }, options => options.PluginHost.InstallDirectory = "custom-plugins");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            var options = app.Services.GetRequiredService<FurionOptions>();
            await Assert.That(options.PluginHost.InstallDirectory).IsEqualTo("custom-plugins");

            using var client = new HttpClient();
            var response = await client.GetAsync(app.Urls.First() + "/furion/missing-plugin/probe", cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证宿主模块两期装配均被调用，构建期注册服务、应用期挂载管道标记
    /// </summary>
    [Test]
    public async Task CreateApp_WithHostModule_InvokesBuilderAndAppPhases()
    {
        ModuleFixtures.EntryHostModule.BuilderPhaseCalls = 0;
        ModuleFixtures.EntryHostModule.AppPhaseCalls = 0;
        ModuleFixtures.EntryHostModule.ResolvedMarker = null;
        using var app = FurionApp.CreateApp(new WebApplicationOptions(), options => options.Modules.Assemblies = [typeof(ModuleFixtures.EntryHostModule).Assembly.GetName().Name!]);

        await Assert.That(ModuleFixtures.EntryHostModule.BuilderPhaseCalls).IsEqualTo(1);
        await Assert.That(ModuleFixtures.EntryHostModule.AppPhaseCalls).IsEqualTo(1);
        await Assert.That(app.Services.GetRequiredService<object>()).IsSameReferenceAs(ModuleFixtures.EntryHostModule.Marker);
        await Assert.That(ModuleFixtures.EntryHostModule.ResolvedMarker).IsSameReferenceAs(ModuleFixtures.EntryHostModule.Marker);
        await Assert.That(((IApplicationBuilder)app).Properties["furion-module"]).IsEqualTo("done");
        await Assert.That(app.Services.GetRequiredService<IFurionPluginAdministration>()).IsNotNull();
    }

    /// <summary>
    /// 验证带停机令牌的 Run 优雅停机
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Run_WithShutdownToken_StopsGracefully(CancellationToken cancellationToken)
    {
        var port = TestHelpers.GetFreePort();
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => FurionApp.Run(new WebApplicationOptions { Args = ["--urls", "http://127.0.0.1:" + port] }, null, cts.Token), cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await TestHelpers.RetryOnTimeoutAsync(() => PollServingAsync(client, new Uri("http://127.0.0.1:" + port), cancellationToken));

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            cts.Cancel();
            await task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
    }

    /// <summary>
    /// 验证已装配宿主启动后可经生命周期停止
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateApp_StartAsync_StopsViaLifetime(CancellationToken cancellationToken)
    {
        await using var app = FurionApp.CreateApp(new WebApplicationOptions { Args = ["--urls", "http://127.0.0.1:0"] });
        await app.StartAsync(cancellationToken);
        try
        {
            var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient();
            var response = await PollServingAsync(client, new Uri(address), cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

            var shutdown = app.WaitForShutdownAsync(cancellationToken);
            lifetime.StopApplication();
            await shutdown.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
        finally
        {
            await app.StopAsync(cancellationToken);
        }
    }

    /// <summary>
    /// 验证省略命令行参数时按空参数投影启动并进入配置校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Run_WithoutArgs_UsesEmptyArguments(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => FurionApp.Run(configure: options => options.PluginHost.InstallDirectory = " ", cancellationToken: cancellationToken)).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("InstallDirectory");
    }

    /// <summary>
    /// 验证静态入口请求受管自重启并返回重启器结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_ResolvesRestarter_ReturnsResult(CancellationToken cancellationToken)
    {
        var lifecycle = new TestHelpers.FakeHostLifecycle { Result = new FurionRestartResult(false, "not launched") };
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        builder.Services.AddSingleton<IFurionHostLifecycle>(lifecycle);
        using var app = builder.Build();
        app.UseFurion();

        var result = await app.Services.GetRequiredService<IFurionHostLifecycle>().RestartAsync(cancellationToken);
        await Assert.That(result.Restarted).IsFalse();
        await Assert.That(result.FailureReason).IsEqualTo("not launched");
        await Assert.That(lifecycle.Calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证携带自重启等待标记的新实例先等待再服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Run_WithRestartWaitMarker_WaitsBeforeServing(CancellationToken cancellationToken)
    {
        Environment.SetEnvironmentVariable(FurionDefaults.RestartWaitVariable, "1");
        try
        {
            var port = TestHelpers.GetFreePort();
            using var cts = new CancellationTokenSource();
            var task = Task.Run(() => FurionApp.Run(new WebApplicationOptions { Args = ["--urls", "http://127.0.0.1:" + port] }, null, cts.Token), cancellationToken);
            try
            {
                using var client = new HttpClient();
                var response = await TestHelpers.RetryOnTimeoutAsync(() => PollServingAsync(client, new Uri("http://127.0.0.1:" + port), cancellationToken));
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            }
            finally
            {
                cts.Cancel();
                await task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(FurionDefaults.RestartWaitVariable, null);
        }
    }

    /// <summary>
    /// 轮询大脑分发面直至可用
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="baseAddress">宿主监听地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分发面响应，未知插件返回 404 表示宿主已服务</returns>
    private static async Task<HttpResponseMessage> PollServingAsync(HttpClient client, Uri baseAddress, CancellationToken cancellationToken)
    {
        var url = new Uri(baseAddress, "/furion/missing-plugin/probe");
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (true) // furion-wait-discipline-ignore: poll loop bounded by an explicit 30s deadline and test cancellation | 为何有界: 等待有显式上限与取消令牌，超时即失败
        {
            try
            {
                return await client.GetAsync(url, cancellationToken);
            }
            catch (HttpRequestException)
            {
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException("The brain dispatch surface did not become ready.");
            }

            await Task.Delay(100, cancellationToken);
        }
    }
}
