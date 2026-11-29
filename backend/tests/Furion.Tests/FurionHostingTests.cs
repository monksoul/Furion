// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scanning;
using Furion.Plugins.Storage;
using Furion.Tests.StartupFixtures;
using Furion.Web.Frontend;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 接入大脑与宿主管道的测试
/// </summary>
/// <remarks>
/// AddFurion 重复调用幂等，只有第一次传入的配置生效。
/// 宿主预注册的存储与配置优先保留，自定义存储会跳过插件模块收集。
/// 前端资源缺失、插件未安装与路径穿越都回 404。
/// </remarks>
public sealed class FurionHostingTests
{
    /// <summary>
    /// 零插件宿主仍可启动并提供宿主端点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_NoPlugins_StartsAndServesHostEndpoint(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        await using var app = builder.Build();
        app.UseFurion();
        app.MapGet("/zero-plugin-probe", static () => "ok");
        var url = await StartAsync(app, cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await client.GetAsync(url + "/zero-plugin-probe", cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("ok");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证依赖注入的插件宿主为运行时宿主
    /// </summary>
    [Test]
    public async Task AddFurion_ResolvesRuntimePluginHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        await Assert.That(app.Services.GetRequiredService<IFurionPluginHost>()).IsTypeOf<FurionPluginRuntimeHost>();
    }

    /// <summary>
    /// 验证大脑查询面经大脑作用域解析
    /// </summary>
    [Test]
    public async Task AddFurion_ResolvesTypeScannerFromBrainScope()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        using var brainScope = app.Services.GetRequiredService<FurionDynamicServiceRegistry>().CreatePluginScope(FurionDefaults.BrainId);
        await Assert.That(brainScope.ServiceProvider.GetRequiredService<IFurionPluginTypeScanner>()).IsTypeOf<FurionPluginTypeScanner>();
    }

    /// <summary>
    /// 触发默认上下文原生库解析的原生调用声明
    /// </summary>
    [DllImport("furion-missing-native-trigger")]
    private static extern void MissingNativeTrigger();

    /// <summary>
    /// 验证默认上下文原生库钩子已挂接且未命中时交回系统默认探测
    /// </summary>
    [Test]
    public async Task UseFurion_DefaultContextNativeHook_FallsBackToSystemProbing()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        await Assert.That(() => MissingNativeTrigger()).ThrowsExactly<DllNotFoundException>();
    }

    /// <summary>
    /// 验证重复调用 AddFurion 幂等且首次配置生效
    /// </summary>
    [Test]
    public async Task AddFurion_Twice_IdempotentWithFirstConfiguration()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginHost.InstallDirectory = "first");
        builder.AddFurion(options => options.PluginHost.InstallDirectory = "second");

        await Assert.That(builder.Services).HasSingleItem(descriptor => descriptor.ServiceType == typeof(FurionOptions));
        await Assert.That(builder.Services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService))).IsEqualTo(13);

        await Assert.That(builder.Services).Contains(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "FurionPluginHealthMonitorWorker");
        await Assert.That(builder.Services).Contains(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "DataProtectionHostedService");
        await Assert.That(builder.Services).Contains(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "FurionRestartReadinessHost");
        await Assert.That(builder.Services).Contains(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "FurionControllerAuthorizationPolicyValidationHost");
        await Assert.That(builder.Services).Contains(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationFactory?.Method.ReturnType.Name == "FurionEventHandlerDeclarationHost");
        using var app = builder.Build();
        app.UseFurion();

        await Assert.That(app.Services.GetRequiredService<FurionOptions>().PluginHost.InstallDirectory).IsEqualTo("first");
        await Assert.That(app.Services.GetRequiredService<IFurionPluginRegistry>()).IsNotNull();
    }

    /// <summary>
    /// 验证显式关闭分发目录时不注册安装器
    /// </summary>
    [Test]
    public async Task AddFurion_BundledDirectoryDisabled_NoInstaller()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginHost.BundledDirectory = null);

        await Assert.That(builder.Services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService))).IsEqualTo(12);
    }

    /// <summary>
    /// 验证宿主预注册的大脑服务按信任模型优先保留
    /// </summary>
    [Test]
    public async Task AddFurion_HostPreRegisteredStore_IsKept()
    {
        var builder = WebApplication.CreateBuilder();
        var store = new FurionInMemoryPluginStore();
        builder.Services.AddSingleton<IFurionPluginStore>(store);
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        await Assert.That(app.Services.GetRequiredService<IFurionPluginStore>()).IsSameReferenceAs(store);
    }

    /// <summary>
    /// 验证前端静态资源 HTTP 服务按扩展名提供资源
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssetEndpoint_ServesAssetsWithContentTypes(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = directory, EnvironmentName = "Test" });
            builder.AddFurion(options => options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn);
            using var app = builder.Build();
            app.UseFurion();
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await registry.InstallAsync(TestHelpers.PackageWithManifest(new FurionPluginManifest
            {
                Id = "demo",
                Name = "演示",
                Version = "1.0.0",
                Entry = "demo.dll",
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            }), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken: cancellationToken);
            var root = Path.Combine(directory, "furion-plugins", "demo", "wwwroot");
            Directory.CreateDirectory(Path.Combine(root, "js"));
            await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(root, "js", "app.js"), "console.log(1);", cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(root, "x.bin"), [1, 2, 3], cancellationToken);
            var url = await StartAsync(app, cancellationToken);
            try
            {
                using var client = new HttpClient();
                var html = await client.GetAsync(url + "/furion/demo/index.html", cancellationToken);
                await Assert.That(html.StatusCode).IsSuccess();
                await Assert.That(html.Content.Headers.ContentType!.ToString()).IsEqualTo("text/html; charset=utf-8");
                await Assert.That(await html.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("<html><base href=\"/furion/demo/\">");
                var js = await client.GetAsync(url + "/furion/demo/js/app.js", cancellationToken);
                await Assert.That(js.Content.Headers.ContentType!.ToString()).IsEqualTo("text/javascript; charset=utf-8");
                var binary = await client.GetAsync(url + "/furion/demo/x.bin", cancellationToken);
                await Assert.That(binary.Content.Headers.ContentType!.ToString()).IsEqualTo("application/octet-stream");
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证资源缺失、插件未安装与路径穿越的状态码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssetEndpoint_MissingUninstalledAndTraversal_ReturnStatusCodes(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = directory, EnvironmentName = "Test" });
            builder.AddFurion(options => options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn);
            using var app = builder.Build();
            app.UseFurion();
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await registry.InstallAsync(TestHelpers.PackageWithManifest(new FurionPluginManifest
            {
                Id = "demo",
                Name = "演示",
                Version = "1.0.0",
                Entry = "demo.dll",
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            }), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken: cancellationToken);
            var frontendRoot = Path.Combine(directory, "furion-plugins", "demo", "wwwroot");
            Directory.CreateDirectory(frontendRoot);
            await File.WriteAllTextAsync(Path.Combine(frontendRoot, "index.html"), "<html>", cancellationToken);
            var url = await StartAsync(app, cancellationToken);
            try
            {
                using var client = new HttpClient();
                await Assert.That((int)(await client.GetAsync(url + "/furion/demo/ghost.png", cancellationToken)).StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
                await Assert.That((int)(await client.GetAsync(url + "/furion/unknown/index.html", cancellationToken)).StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
                await Assert.That((int)(await client.GetAsync(url + "/furion/demo/..%2F..%2Fsecret.txt", cancellationToken)).StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
                await Assert.That((int)(await client.GetAsync(url + "/unknown-root", cancellationToken)).StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
                await Assert.That((int)(await client.GetAsync(url + "/abc/def/ghi", cancellationToken)).StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
                await Assert.That((int)(await client.GetAsync(url + "/furion/demo/missing.js", cancellationToken)).StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
                var defaultEntry = await client.GetAsync(url + "/furion/demo", cancellationToken);
                await Assert.That(defaultEntry.StatusCode).IsSuccess();
                await Assert.That(await defaultEntry.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("<html><base href=\"/furion/demo/\">");
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证内容类型按扩展名解析
    /// </summary>
    [Test]
    public async Task ResolveContentType_MapsExtensions()
    {
        await Assert.That(FurionFrontendContentTypes.Resolve("index.html")).IsEqualTo("text/html; charset=utf-8");
        await Assert.That(FurionFrontendContentTypes.Resolve("legacy.htm")).IsEqualTo("text/html; charset=utf-8");
        await Assert.That(FurionFrontendContentTypes.Resolve("a/b.png")).IsEqualTo("image/png");
        await Assert.That(FurionFrontendContentTypes.Resolve("robots.txt")).IsEqualTo("text/plain");
        await Assert.That(FurionFrontendContentTypes.Resolve("app.mjs")).IsEqualTo("text/javascript; charset=utf-8");
        await Assert.That(FurionFrontendContentTypes.Resolve("manifest.webmanifest")).IsEqualTo("application/manifest+json; charset=utf-8");
        await Assert.That(FurionFrontendContentTypes.Resolve("hero.avif")).IsEqualTo("image/avif");
        await Assert.That(FurionFrontendContentTypes.Resolve("font.ttf")).IsEqualTo("application/x-font-ttf");
        await Assert.That(FurionFrontendContentTypes.Resolve("manual.pdf")).IsEqualTo("application/pdf");
        await Assert.That(FurionFrontendContentTypes.Resolve("app.wasm")).IsEqualTo("application/wasm");
        await Assert.That(FurionFrontendContentTypes.Resolve("a/b.unknown")).IsEqualTo("application/octet-stream");
    }

    /// <summary>
    /// 验证宿主未注册配置时 AddFurion 按空配置处理
    /// </summary>
    [Test]
    public async Task AddFurion_MissingConfiguration_FallsBackToEmpty()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.RemoveAll<IConfiguration>();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

        await Assert.That(configuration.AsEnumerable()).IsEmpty();
        await Assert.That(registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证宿主以类型注册配置时启动阶段按空配置处理且装配可用
    /// </summary>
    [Test]
    public async Task AddFurion_TypeRegisteredConfiguration_FallsBackToEmpty()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.RemoveAll<IConfiguration>();
        builder.Services.AddSingleton(typeof(IConfiguration), typeof(ConfigurationManager));
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

        await Assert.That(configuration.AsEnumerable()).IsEmpty();
        await Assert.That(registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证宿主以工厂注册配置时 AddFurion 正确解析
    /// </summary>
    [Test]
    public async Task AddFurion_FactoryRegisteredConfiguration_IsResolved()
    {
        var configuration = new ConfigurationManager();
        var builder = WebApplication.CreateBuilder();
        builder.Services.RemoveAll<IConfiguration>();
        builder.Services.AddSingleton<IConfiguration>(_ => configuration);
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var resolved = app.Services.GetRequiredService<IConfiguration>();

        await Assert.That(resolved).IsSameReferenceAs(configuration);
        resolved["probe:key"] = "probe-value";
        await Assert.That(configuration["probe:key"]).IsEqualTo("probe-value");
        await Assert.That(app.Services.GetRequiredService<IFurionPluginRegistry>().Installed).IsEmpty();
    }

    /// <summary>
    /// 验证宿主自定义存储在构建期跳过插件模块收集但不拒绝装配
    /// </summary>
    /// <remarks>
    /// 仅支持实例注册或 FurionFileSystemPluginStore 类型注册。
    /// </remarks>
    [Test]
    public async Task AddFurion_CustomStore_SkipsPluginModuleCollectionButAssembles()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IFurionPluginStore, FurionInMemoryPluginStore>();

        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        await Assert.That(app.Services.GetRequiredService<IFurionPluginRegistry>()).IsNotNull();
        await Assert.That(app.Services.GetRequiredService<IFurionPluginStore>()).IsTypeOf<FurionInMemoryPluginStore>();
    }

    /// <summary>
    /// 验证不使用 Run 的宿主同样获得自重启端口等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_WithRestartWaitMarker_ManualHostingWaitsThenServes(CancellationToken cancellationToken)
    {
        Environment.SetEnvironmentVariable(FurionDefaults.RestartWaitVariable, "1");
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.AddFurion();
            using var app = builder.Build();
            app.UseFurion();
            var url = await StartAsync(app, cancellationToken);
            try
            {
                using var client = new HttpClient();
                var response = await client.GetAsync(url + "/furion/missing-plugin/probe", cancellationToken);
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(FurionDefaults.RestartWaitVariable, null);
        }
    }

    /// <summary>
    /// 验证重复调用 UseFurion 幂等且保持可服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_Twice_IsIdempotent(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        await Assert.That(app.UseFurion()).IsSameReferenceAs(app);
        await Assert.That(app.UseFurion()).IsSameReferenceAs(app);
        var url = await StartAsync(app, cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await client.GetAsync(url + "/furion/missing-plugin/probe", cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证空构建器与空服务集合各自抛出参数空异常
    /// </summary>
    [Test]
    public async Task AddFurion_NullBuilderAndNullServices_ThrowArgumentNullException()
    {
        var builderException = (await Assert.That(() => FurionApplicationBuilderExtensions.AddFurion(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(builderException.ParamName).IsEqualTo("builder");

        var servicesException = (await Assert.That(() => FurionApplicationBuilderExtensions.AddFurion(null!, null, null)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(servicesException.ParamName).IsEqualTo("services");
    }

    /// <summary>
    /// 验证空应用构建器抛出参数空异常
    /// </summary>
    [Test]
    public async Task UseFurion_NullApp_ThrowsArgumentNullException()
    {
        using var app = WebApplication.CreateBuilder().Build();

        var exception = (await Assert.That(() => FurionApplicationBuilderExtensions.UseFurion(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("app");
    }

    /// <summary>
    /// 验证非法配置抛出参数异常
    /// </summary>
    [Test]
    public async Task AddFurion_InvalidOptions_ThrowsArgumentException()
    {
        var builder = WebApplication.CreateBuilder();

        var exception = (await Assert.That(() => builder.AddFurion(options => options.PluginHost.InstallDirectory = " ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("InstallDirectory");
    }

    /// <summary>
    /// 验证已安装插件在宿主启动时激活，模块服务、中间件与端点不重启即生效
    /// </summary>
    /// <remarks>
    /// 夹具目录与记录手工落盘，没有安装期哈希表，因此关闭强制完整性校验。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartupPhases_RealHost_RegistersServicesAndMiddleware(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var options = new FurionOptions();
            var pluginDirectory = new FurionFileSystemPluginStorage(options, environment).GetInstallPath("fixture");
            Directory.CreateDirectory(pluginDirectory);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Furion.Tests.StartupFixtures.dll"), Path.Combine(pluginDirectory, "Furion.Tests.StartupFixtures.dll"));
            var store = new FurionFileSystemPluginStore(options, environment);
            await store.SaveAsync(new FurionPluginRecord
            {
                PluginId = "fixture",
                Manifest = new FurionPluginManifest { Id = "fixture", Name = "fixture", Version = "1.0.0" },
                State = FurionPluginState.Enabled,
                InstallPath = pluginDirectory,
                InstalledAt = DateTimeOffset.UnixEpoch,
                Entry = "Furion.Tests.StartupFixtures.dll"
            }, cancellationToken);

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = directory, EnvironmentName = "Test" });
            builder.AddFurion(options => options.PluginHost.RequirePackageIntegrity = false);
            using var app = builder.Build();
            app.UseFurion();
            var url = await StartAsync(app, cancellationToken);
            try
            {
                using var client = new HttpClient();
                var response = await client.GetAsync(url + "/furion/fixture/probe", cancellationToken);
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("fixture");
                await Assert.That(response.Headers.GetValues(StartupFixtureModule.ConfiguredHeaderName).Single()).IsEqualTo("true");

                var missing = await client.GetAsync(url + "/furion/missing-plugin/probe", cancellationToken);
                await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证事件处理器声明在启动阶段异步完成
    /// </summary>
    /// <remarks>
    /// 声明宿主先启动，插件激活后订阅事件处理器。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EventHandlerDeclaration_CompletesWithoutBlockingStartupThread(CancellationToken cancellationToken)
    {
        var declarationHelper = typeof(FurionEventHandlerModule)
            .GetMethod("StartDeclaration", BindingFlags.Static | BindingFlags.NonPublic);
        await Assert.That(declarationHelper).IsNull()
            .Because("the synchronous declaration helper must be replaced by an async startup phase");

        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var hostedServices = app.Services.GetServices<IHostedService>().ToArray();
        var declarationIndex = Array.FindIndex(hostedServices, service => service.GetType().Name == "FurionEventHandlerDeclarationHost");
        var startupIndex = Array.FindIndex(hostedServices, service => service.GetType().Name == "FurionPluginStartupHost");

        await Assert.That(declarationIndex).IsGreaterThanOrEqualTo(0);
        await Assert.That(startupIndex).IsGreaterThan(declarationIndex)
            .Because("the event-handler declaration must be registered before plugins are activated");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await StartAsync(app, timeout.Token);
        await app.StopBoundedAsync(cancellationToken: cancellationToken);
    }

    /// <summary>
    /// 启动宿主并返回实际访问地址
    /// </summary>
    /// <param name="app">Web 应用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>实际访问地址</returns>
    private static async Task<string> StartAsync(WebApplication app, CancellationToken cancellationToken)
    {
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return app.Urls.First();
    }

    /// <summary>
    /// 验证依赖注入注册中心与假宿主的完整流转
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegistryViaDi_PlaceholderHost_TransitionsStates(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = TestHelpers.CreateTempDirectory(), EnvironmentName = "Test" });
        builder.AddFurion(options => options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn);
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        using var app = builder.Build();
        app.UseFurion();
        var url = await StartAsync(app, cancellationToken);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await ((IFurionPluginRegistryLifecycle)registry).InitializeAsync(cancellationToken);

            var chain = await registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);

            var disabled = await registry.DisableAsync("demo", null, cancellationToken);
            await Assert.That((await Assert.That(disabled).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Disabled);

            await registry.UninstallAsync("demo", null, cancellationToken);
            await Assert.That(registry.IsInstalled("demo")).IsFalse();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }
}
