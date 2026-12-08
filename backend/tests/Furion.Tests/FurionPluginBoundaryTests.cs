// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using System.Net;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件可见面的越界拒绝测试集合
/// </summary>
/// <remarks>
/// 验证插件拿不到大脑内部控制面，HTTP 客户端路径越界被拒。
/// 开发插件只进运行面，宿主端点不收窄。
/// </remarks>
public sealed class FurionPluginBoundaryTests
{
    /// <summary>
    /// 验证观测缓冲只对管理控制台槽位可解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RequestScope_ObservabilityBuffers_AreAdminOnly(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        try
        {
            using var app = TestHelpers.CreateApp(contentRoot);
            await app.StartAsync(cancellationToken: cancellationToken);
            var services = app.App.Services;
            var boundary = services.GetRequiredService<FurionPluginAdministrationBoundary>();
            var buffers = services.GetRequiredService<IFurionEventBuffer>();
            await Assert.That(boundary.IsProtectedFor("ordinary-plugin", typeof(IFurionEventBuffer))).IsTrue()
                .Because("the observation buffers are brain-owned management contracts.");
            await Assert.That(boundary.IsProtectedFor("ordinary-plugin", typeof(IFurionLogBuffer))).IsTrue();
            using var ordinaryOwn = new ServiceCollection().BuildServiceProvider();
            using var adminOwn = new ServiceCollection().BuildServiceProvider();
            var ordinary = new FurionPluginServiceScope(
                "ordinary-plugin",
                () => ordinaryOwn,
                services,
                grantHostPlatformServices: true,
                isProtectedAdministrationContract: type => boundary.IsProtectedFor("ordinary-plugin", type));
            var admin = new FurionPluginServiceScope(
                "furion-sandbox",
                () => adminOwn,
                services,
                grantHostPlatformServices: true,
                grantPluginAdministration: true,
                isProtectedAdministrationContract: type => boundary.IsProtectedFor("furion-sandbox", type));

            await Assert.That(ordinary.GetService(typeof(IFurionEventBuffer))).IsNull()
                .Because("ordinary plugins must not read the shared event buffer.");
            await Assert.That(ordinary.IsService(typeof(IFurionLogBuffer))).IsFalse()
                .Because("ordinary plugins must not advertise the shared log buffer.");
            await Assert.That(admin.GetService(typeof(IFurionEventBuffer))).IsSameReferenceAs(buffers)
                .Because("the admin console slot keeps observation access.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证租户切换不在插件可见契约上
    /// </summary>
    [Test]
    public async Task TenantContract_HasNoSwitchSurface()
    {
        await Assert.That(typeof(IFurionTenant).GetMethod("Change")).IsNull();
        await Assert.That(typeof(IFurionTenant).GetMembers()).DoesNotContain(static member => member.Name == "Change");

        var scope = typeof(IFurionTenant).Assembly.GetType("Furion.Tenancy.IFurionTenantScope");
        await Assert.That(scope).IsNotNull();
        await Assert.That(scope!.IsPublic).IsTrue().Because("IFurionTenantScope is a public tenant contract; plugins may implement a custom scope.");
    }

    /// <summary>
    /// 验证身份只暴露身份成员
    /// </summary>
    [Test]
    public async Task Identity_ExposesOnlyIdentityMembers()
    {
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("Storage")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("Process")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("Database")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("Events")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("UnitOfWork")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("Outbox")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperty("Saga")).IsNull();
        await Assert.That(typeof(IFurionPluginIdentity).GetProperties()).Count().IsEqualTo(7);
        await Assert.That(Array.FindAll(typeof(IFurionPluginIdentity).GetMethods(), static method => !method.IsSpecialName)).IsEmpty();
    }

    /// <summary>
    /// 验证插件容器已释放时解析抛对象已释放且不视为可解析
    /// </summary>
    [Test]
    public async Task PluginServiceView_DisposedPluginProvider_ThrowsAndIsNotService()
    {
        using var host = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();
        var own = new ServiceCollection()
            .AddSingleton<DisposedPluginService>()
            .BuildServiceProvider();
        own.Dispose();

        var view = new FurionPluginServiceScope("demo", () => own, host);

        await Assert.That(() => view.GetService(typeof(ILoggerFactory))).ThrowsExactly<ObjectDisposedException>();
        await Assert.That(() => view.GetService(typeof(DisposedPluginService))).ThrowsExactly<ObjectDisposedException>();
        await Assert.That(view.IsService(typeof(DisposedPluginService))).IsFalse();
    }

    /// <summary>
    /// 验证装入跨插件解析器后框架服务仍判定为可解析
    /// </summary>
    /// <remarks>
    /// 跨插件解析器存在时仍识别宿主框架服务。
    /// 非框架契约不回退宿主，宿主容器里的同名注册不泄漏给插件。
    /// </remarks>
    [Test]
    public async Task PluginServiceView_WithCrossPluginResolver_StillReportsFrameworkServices()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<PluginOwnedMarker>()
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(provider);
        var resolver = new FurionCrossPluginResolver(registry);
        var view = new FurionPluginServiceScope(
            "demo",
            () => registry.GetPluginProvider("demo"),
            provider,
            crossPluginResolver: resolver.Resolve,
            crossPluginCanResolve: resolver.CanResolve);

        await Assert.That(view.IsService(typeof(IConfiguration))).IsTrue();
        await Assert.That(view.IsService(typeof(IMemoryCache))).IsTrue();
        await Assert.That(view.GetService(typeof(IConfiguration))).IsSameReferenceAs(provider.GetRequiredService<IConfiguration>());
        await Assert.That(view.GetService(typeof(IMemoryCache))).IsSameReferenceAs(provider.GetRequiredService<IMemoryCache>());

        await Assert.That(view.GetService(typeof(PluginOwnedMarker))).IsNull();
        await Assert.That(view.IsService(typeof(PluginOwnedMarker))).IsFalse();
    }

    /// <summary>
    /// 验证受限视图只放行自有注册与框架面，内部控制面不可达
    /// </summary>
    [Test]
    public async Task PluginServiceView_BlocksRootContainerEscapes()
    {
        using var testContext = new RegistryTestContext();
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddSingleton<IClientErrorFactory, FrameworkSurfaceProbe>()
            .AddSingleton<IFurionPluginAdministration>(new FurionPluginAdministration(testContext.Registry))
            .AddSingleton(testContext.Registry)
            .AddSingleton<IFurionEventBus>(new FurionEventBus(NullLogger<FurionEventBus>.Instance))
            .AddSingleton<FurionBoundaryProbeOptions>()
            .AddSingleton<FurionBoundaryUnmarkedOptions>()
            .AddSingleton<IFurionTenant>(new FurionTenant())
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddKeyedSingleton<IConfiguration>("k", new ConfigurationBuilder().Build())
            .AddSingleton<IHostEnvironment>(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()))
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton<IFurionHostLifecycle>(new TestHelpers.FakeHostLifecycle())
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(provider);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), provider);

        await Assert.That(view.GetService(typeof(IServiceProvider))).IsSameReferenceAs(view);
        await Assert.That(view.IsService(typeof(IServiceProviderIsKeyedService))).IsTrue();
        await Assert.That(view.GetService(typeof(IServiceProviderIsKeyedService))).IsSameReferenceAs(view);
        await Assert.That(view.GetService(typeof(IFurionPluginAdministration))).IsNull();
        await Assert.That(view.GetService(typeof(ILoggerFactory))).IsNotNull();
        await Assert.That(view.GetService(typeof(ILogger<FurionPluginBoundaryTests>))).IsNotNull();
        await Assert.That(view.GetService(typeof(IConfiguration))).IsNotNull();
        await Assert.That(view.GetService(typeof(IHostEnvironment))).IsNotNull();
        await Assert.That(view.GetService(typeof(FurionBoundaryProbeOptions))).IsNull();
        await Assert.That(view.GetService(typeof(FurionBoundaryUnmarkedOptions))).IsNull();
        await Assert.That(view.GetService(typeof(IHttpContextAccessor))).IsNotNull();
        await Assert.That(view.GetService(typeof(IMemoryCache))).IsNotNull();
        await Assert.That(view.GetService(typeof(IClientErrorFactory))).IsNotNull();

        await Assert.That(view.GetService(typeof(IFurionPluginRegistry))).IsNull();
        await Assert.That(view.GetService(typeof(IFurionPluginIdentityProvider))).IsNull();
        await Assert.That(view.GetService(typeof(IFurionEventBus))).IsNull();
        await Assert.That(view.GetService(typeof(IFurionTenant))).IsNull();
        await Assert.That(view.GetService(typeof(IFurionHostLifecycle))).IsNull();
        await Assert.That((IEnumerable<IFurionPluginAdministration>)view.GetService(typeof(IEnumerable<IFurionPluginAdministration>))!).IsEmpty();
        await Assert.That((IEnumerable<IFurionEventBus>)view.GetService(typeof(IEnumerable<IFurionEventBus>))!).IsEmpty();
        await Assert.That(() => view.GetService(null!)).ThrowsExactly<ArgumentNullException>();

        await Assert.That(view.GetKeyedService(typeof(IConfiguration), "k")).IsNotNull();
        await Assert.That(view.GetRequiredKeyedService(typeof(IConfiguration), "k")).IsNotNull();
        await Assert.That(view.GetKeyedService(typeof(IConfiguration), "missing")).IsNull();
        await Assert.That(view.GetKeyedService(typeof(IFurionPluginRegistry), "k")).IsNull();
        await Assert.That(() => view.GetRequiredKeyedService(typeof(IConfiguration), "missing")).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => view.GetKeyedService(null!, "k")).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证键控解析的回退链
    /// </summary>
    [Test]
    public async Task PluginServiceView_KeyedResolution_FallsBackThroughNullConditionals()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton<IConfiguration>("k", new ConfigurationBuilder().Build());
        var host = services.BuildServiceProvider();
        var plainView = new FurionPluginServiceScope("demo", () => new PlainServiceProvider(), host);
        await Assert.That(plainView.GetKeyedService(typeof(IConfiguration), "k")).IsNotNull();
        var fullyPlain = new FurionPluginServiceScope("demo", () => new PlainServiceProvider(), new PlainServiceProvider());
        await Assert.That(fullyPlain.GetKeyedService(typeof(IConfiguration), "k")).IsNull();
        await Assert.That(fullyPlain.GetKeyedService(typeof(IFurionPluginRegistry), "k")).IsNull();
    }

    /// <summary>
    /// 验证生命周期只给受限视图且服务器与托管服务不可解析
    /// </summary>
    [Test]
    public async Task PluginServiceView_BlocksHostLifecycleAndTransportSurfaces()
    {
        using var provider = new ServiceCollection()
            .AddSingleton<IHostApplicationLifetime, FakeApplicationLifetime>()
            .AddSingleton<IServer, FakeServer>()
            .AddSingleton<IHostedService, FakeHostedService>()
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(provider);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), provider);

        var lifetime = (await Assert.That(view.GetService(typeof(IHostApplicationLifetime))).IsTypeOf<FurionPluginHostLifetimeView>())!;
        await Assert.That(lifetime.StopApplication).ThrowsExactly<InvalidOperationException>();
        await Assert.That(view.GetService(typeof(IServer))).IsNull();
        await Assert.That(view.GetService(typeof(IHostedService))).IsNull();
        await Assert.That((IEnumerable<IHostedService>)view.GetService(typeof(IEnumerable<IHostedService>))!).IsEmpty();
        await Assert.That(view.IsService(typeof(IHostApplicationLifetime))).IsTrue();
        await Assert.That(view.IsService(typeof(IServer))).IsFalse();
    }

    /// <summary>
    /// 验证复数解析返回只读生命周期视图
    /// </summary>
    [Test]
    public async Task PluginServiceView_PluralHostLifetime_IsGuarded()
    {
        using var provider = new ServiceCollection()
            .AddSingleton<IHostApplicationLifetime, FakeApplicationLifetime>()
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(provider);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), provider);

        var lifetimes = (IEnumerable<IHostApplicationLifetime>)view.GetService(typeof(IEnumerable<IHostApplicationLifetime>))!;
        var lifetime = (await Assert.That(lifetimes).HasSingleItem())!;
        await Assert.That(lifetime).IsTypeOf<FurionPluginHostLifetimeView>();
        await Assert.That(lifetime.StopApplication).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证放开宿主平台服务后仍拿不到宿主控制面
    /// </summary>
    [Test]
    public async Task PluginServiceView_GrantedHostPlatformServices_StillBlocksControlSurface()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var view = new FurionPluginServiceScope("demo", () => provider, provider, grantHostPlatformServices: true);

        await Assert.That(view.GetService(typeof(IHost))).IsNull();
        await Assert.That(view.GetService(typeof(IServer))).IsNull();
        await Assert.That(view.GetService(typeof(IHostLifetime))).IsNull();
        await Assert.That(view.IsService(typeof(IHost))).IsFalse();
    }

    /// <summary>
    /// 只回答服务解析的宿主生命周期假实现
    /// </summary>
    private sealed class FakeApplicationLifetime : IHostApplicationLifetime
    {
        /// <inheritdoc />
        public CancellationToken ApplicationStarted => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => CancellationToken.None;

        /// <inheritdoc />
        public void StopApplication()
        {
        }
    }

    /// <summary>
    /// 解析判定用的服务器假实现
    /// </summary>
    private sealed class FakeServer : IServer
    {
        /// <inheritdoc />
        public IFeatureCollection Features { get; } = new FeatureCollection();

        /// <inheritdoc />
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// 解析判定用的托管服务假实现
    /// </summary>
    private sealed class FakeHostedService : IHostedService
    {
        /// <inheritdoc />
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 任何服务都解析为空的假服务提供器
    /// </summary>
    /// <remarks>
    /// 任何服务都返回空，模拟插件侧没有任何注册的空容器。
    /// 测试用它验证键控解析一路回退到空。
    /// </remarks>
    private sealed class PlainServiceProvider : IServiceProvider
    {
        /// <inheritdoc />
        public object? GetService(Type serviceType) => null;
    }

    /// <summary>
    /// 验证插件管理面委派注册中心并在非法输入上抛异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginAdministration_DelegatesAndRejects(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var administration = new FurionPluginAdministration(testContext.Registry);

        await administration.InitializeAsync(cancellationToken);
        await Assert.That(administration.Installed).IsNotNull();
        await Assert.That(administration.IsInstalled(FurionDefaults.BrainId)).IsTrue();
        await Assert.That(administration.IsActive(FurionDefaults.BrainId)).IsTrue();
        await Assert.That(administration.Find("ghost-plugin")).IsNull();
        await Assert.That(administration.IsInstalled("ghost-plugin")).IsFalse();
        await Assert.That(administration.FindDependents(FurionDefaults.BrainId)).IsEmpty();
        _ = administration.PendingRestarts;
        _ = administration.PendingCleanup;

        await Assert.That(() => administration.IsInstalled(" ")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => administration.Find(" ")).ThrowsExactly<ArgumentException>();
        await Assert.That(async () => await administration.EnableAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(async () => await administration.DisableAsync(" ", null, cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(async () => await administration.UninstallAsync(" ", null, cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(async () => await administration.InstallAsync(null!, null, cancellationToken)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(async () => await administration.UninstallAsync("ghost-plugin", null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>();
        await Assert.That(async () => await administration.EnableAsync("ghost-plugin", cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>();
        await Assert.That(async () => await administration.DisableAsync("ghost-plugin", null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>();
    }

    /// <summary>
    /// 验证根前端记录回退开发加载且停机后为空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_ActiveRootMount_FallsBackToDeveloperPaths(CancellationToken cancellationToken)
    {
        var devDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var manifest = new FurionPluginManifest { Id = "dev-root", Name = "dev-root", Version = "1.0.0", Shape = FurionPluginShape.Frontend, MountAt = FurionPluginMountSlot.Root, Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" } };
            File.WriteAllText(Path.Combine(devDirectory, "furion-plugin.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            using var testContext = new RegistryTestContext(options: new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [devDirectory]
                }
            });
            var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

            await lifecycle.ActivatePendingAsync(cancellationToken);
            var record = testContext.Registry.ActiveRootMountRecord;
            await Assert.That(record).IsNotNull();
            await Assert.That(record!.PluginId).IsEqualTo("dev-root");

            await lifecycle.ShutdownAsync(cancellationToken);
            await Assert.That(testContext.Registry.ActiveRootMountRecord).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(devDirectory, wait: true);
        }
    }

    /// <summary>
    /// 验证运行面合并开发加载且管理操作仍只认已安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginAdministration_Running_IncludesDeveloperPaths(CancellationToken cancellationToken)
    {
        var devDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(devDirectory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-running")));
            using var testContext = new RegistryTestContext(options: new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [devDirectory]
                }
            });
            var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
            await lifecycle.ActivatePendingAsync(cancellationToken);
            var administration = new FurionPluginAdministration(testContext.Registry);

            await Assert.That(administration.Running).Contains(record => record.PluginId == "dev-running");
            await Assert.That(administration.Installed).DoesNotContain(record => record.PluginId == "dev-running");
            await Assert.That(administration.IsInstalled("dev-running")).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(devDirectory, wait: true);
        }
    }

    /// <summary>
    /// 验证端点客户端拒绝非法路径
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("../admin/secret")]
    [Arguments("http://evil.example/x")]
    public async Task EndpointClient_RejectsInvalidPath(string path, CancellationToken cancellationToken)
    {
        using var handler = new RecordingHandler();
        var client = CreateEndpointClient(handler);

        var exception = (await Assert.That(async () => await client.GetAsync<object>("demo", path, cancellationToken)).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("uri");
        await Assert.That(handler.Requests).IsEmpty();
    }

    /// <summary>
    /// 创建端点调用客户端
    /// </summary>
    /// <param name="handler">消息处理器</param>
    /// <returns>端点调用客户端</returns>
    private static FurionPluginEndpointClient CreateEndpointClient(HttpMessageHandler handler)
        => new(static id => "furion/" + id, "caller", "http://localhost", new HttpClient(handler), new FurionPluginCallKey(), new FurionPluginCallDepth());

    /// <summary>
    /// 验证租户上下文不可切换时中间件仍正常续行
    /// </summary>
    [Test]
    public async Task TenantMiddleware_NonScopeTenant_ContinuesWithoutSwitching()
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddSingleton<IFurionTenantResolver>(new FixedTenantResolver()).BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        var reached = false;
        var middleware = new FurionTenantMiddleware(
            _ => { reached = true; return Task.CompletedTask; },
            new NonScopeTenant(),
            NullLogger<FurionTenantMiddleware>.Instance);
        await middleware.InvokeAsync(context);

        await Assert.That(reached).IsTrue();
        await Assert.That(context.Features.Get<IFurionTenantFeature>()).IsNotNull();
    }

    /// <summary>
    /// 验证受限视图先回答插件自有的运行时注册
    /// </summary>
    [Test]
    public async Task PluginServiceView_PrefersPluginOwnedRegistrations()
    {
        using var provider = new ServiceCollection().AddLogging().BuildServiceProvider();
        var dynamicServices = new FurionDynamicServiceRegistry(provider);
        dynamicServices.Register("demo", ServiceDescriptor.Singleton<PluginOwnedMarker, PluginOwnedMarker>());
        var view = new FurionPluginServiceScope("demo", () => dynamicServices.GetPluginProvider("demo"), provider);

        await Assert.That(view.GetService(typeof(PluginOwnedMarker))).IsNotNull();
        await Assert.That(view.GetService(typeof(UnregisteredMarker))).IsNull();
    }

    /// <summary>
    /// 验证未重写运行面时运行记录取已安装记录
    /// </summary>
    /// <remarks>
    /// 接口默认实现返回 <see cref="IFurionPluginQuery.Installed" />。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginAdministration_InitializeWithoutOverride_RunningFallsBackToInstalled(CancellationToken cancellationToken)
    {
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = TestHelpers.Manifest("demo"),
            State = FurionPluginState.Enabled,
            InstallPath = "/tmp/demo",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        };
        IFurionPluginAdministration administration = new MinimalAdministration(record);
        await administration.InitializeAsync(cancellationToken);
        var running = (await Assert.That(administration.Running).HasSingleItem())!;
        await Assert.That(running).IsEqualTo(record);
    }

    /// <summary>
    /// 验证请求面只放行框架面，内部控制面不可达
    /// </summary>
    [Test]
    public async Task RequestScope_BlocksInternalEscapes()
    {
        using var app = await BootPluginEndpointsAsync([
            ("alpha", "/admin", "RouteFixtures:ProbeAdministration"),
            ("alpha", "/tenant", "RouteFixtures:ProbeTenant"),
            ("alpha", "/events", "RouteFixtures:ProbeEventBus"),
            ("alpha", "/event-buffer", "RouteFixtures:ProbeEventBuffer"),
            ("alpha", "/config", "RouteFixtures:ProbeConfiguration"),
            ("alpha", "/options", "RouteFixtures:ProbeOptions"),
            ("alpha", "/escape-provider", "RouteFixtures:ProbeFacadeProvider"),
            ("alpha", "/escape-registry", "RouteFixtures:ProbeRegistry"),
            ("alpha", "/escape-scope", "RouteFixtures:ProbeScopeFactory")]);
        using var client = new HttpClient();
        var url = app.Urls.First();

        await Assert.That(await ProbeAsync(client, url + "/furion/alpha/config")).IsEqualTo("served");

        foreach (var path in new[] { "/tenant", "/events" })
        {
            await Assert.That(await ProbeAsync(client, url + "/furion/alpha" + path)).IsEqualTo("served");
        }

        foreach (var path in new[] { "/admin", "/options", "/event-buffer", "/escape-provider", "/escape-registry", "/escape-scope" })
        {
            await Assert.That(await ProbeAsync(client, url + "/furion/alpha" + path)).IsEqualTo("blocked");
        }
    }

    /// <summary>
    /// 验证请求面只回答请求插件自身的身份与自有运行时注册
    /// </summary>
    [Test]
    public async Task RequestScope_ServesOwnFacadeAndDynamicRegistration()
    {
        using var app = await BootPluginEndpointsAsync(
            [
                ("alpha", "/identity", "RouteFixtures:ProbeOwnFacade"),
                ("beta", "/identity", "RouteFixtures:ProbeOwnFacade"),
                ("alpha", "/dynamic", "RouteFixtures:ProbeDynamic")
            ],
            services => services.GetRequiredService<FurionDynamicServiceRegistry>().Register("alpha", ServiceDescriptor.Singleton(typeof(FurionRequestScopeMarker), new FurionRequestScopeMarker("own-value"))));
        using var client = new HttpClient();
        var url = app.Urls.First();

        await Assert.That(await ProbeAsync(client, url + "/furion/alpha/identity")).IsEqualTo("alpha");
        await Assert.That(await ProbeAsync(client, url + "/furion/beta/identity")).IsEqualTo("beta");
        await Assert.That(await ProbeAsync(client, url + "/furion/alpha/dynamic")).IsEqualTo("own-value");
    }

    /// <summary>
    /// 验证自定义结果的执行窗口同样拿不到大脑内部面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RequestScope_CustomResultExecutionStaysRestricted(CancellationToken cancellationToken)
    {
        using var app = await BootPluginEndpointsAsync([("alpha", "/result-escape", "RouteFixtures:ProbeResultEscape")]);
        using var client = new HttpClient();

        var response = await client.GetAsync(app.Urls.First() + "/furion/alpha/result-escape", cancellationToken);

        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("blocked");
    }

    /// <summary>
    /// 验证响应完成回调仍拿不到大脑内部面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RequestScope_ResponseCompletionStaysRestricted(CancellationToken cancellationToken)
    {
        FurionOnCompletedProbe.Reset();
        using var app = await BootPluginEndpointsAsync([("alpha", "/oncompleted", "RouteFixtures:ProbeOnCompletedEscape")]);
        using var client = new HttpClient();

        var response = await client.GetAsync(app.Urls.First() + "/furion/alpha/oncompleted", cancellationToken);

        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(await FurionOnCompletedProbe.WaitAsync().WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)).IsEqualTo("blocked");
    }

    /// <summary>
    /// 验证收窄只影响插件端点，宿主端点不受影响
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RequestScope_LeavesHostEndpointsUnrestricted(CancellationToken cancellationToken)
    {
        using var app = await BootPluginEndpointsAsync([], hostEndpoints: application => application.MapGet("/host-probe", (HttpContext context) => context.RequestServices.GetService<IFurionPluginIdentityProvider>() is null ? "blocked" : "leaked"));
        using var client = new HttpClient();

        var response = await client.GetAsync(app.Urls.First() + "/host-probe", cancellationToken);
        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("leaked");
    }

    /// <summary>
    /// 读取探针端点的响应文本
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">请求地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应文本</returns>
    private static async Task<string> ProbeAsync(HttpClient client, string url, CancellationToken cancellationToken = default)
    {
        var response = await client.GetAsync(url, cancellationToken);
        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>
    /// 装配并启动插件端点边界测试宿主
    /// </summary>
    /// <param name="declarations">端点声明组，含插件标识、路径、处理器</param>
    /// <param name="configure">启动前容器配置，默认空</param>
    /// <param name="hostEndpoints">宿主端点映射，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 应用</returns>
    private static async Task<WebApplication> BootPluginEndpointsAsync((string PluginId, string Path, string Handler)[] declarations, Action<IServiceProvider>? configure = null, Action<WebApplication>? hostEndpoints = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = TestHelpers.CreateTempDirectory(), EnvironmentName = "Test" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion();
        var app = builder.Build();
        app.UseFurion();
        configure?.Invoke(app.Services);
        hostEndpoints?.Invoke(app);
        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        foreach (var (pluginId, path, handler) in declarations)
        {
            source.Add(FurionDeclarativeEndpointFactory.Create(pluginId, new FurionPluginEndpoint { Method = "GET", Path = path, Handler = handler, Anonymous = true }, typeof(RouteFixtures).Assembly, app.Services));
        }

        await app.StartBoundedAsync(cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        return app;
    }

    /// <summary>
    /// 插件自有运行时注册的空标记类
    /// </summary>
    /// <remarks>
    /// 测试把它注册到 demo 插件名下，验证受限视图先回答插件自己的运行时注册。
    /// 对照的未注册标记类型，视图必须返回空。
    /// </remarks>
    private sealed class PluginOwnedMarker;

    /// <summary>
    /// 宿主容器里注册的插件自有选项探针
    /// </summary>
    /// <remarks>
    /// 选项类服务不回退宿主容器，插件必须在自己的容器里注册才能解析。
    /// </remarks>
    private sealed class FurionBoundaryProbeOptions;

    /// <summary>
    /// 不实现选项标记接口的对照探针类
    /// </summary>
    /// <remarks>
    /// 宿主容器里注册它。
    /// 测试验证普通服务在插件受限视图里同样不会从宿主回退。
    /// </remarks>
    private sealed class FurionBoundaryUnmarkedOptions;

    /// <summary>
    /// 从未注册的空标记接口
    /// </summary>
    /// <remarks>
    /// 任何容器都不注册它，测试用它对照验证视图对未知类型返回空。
    /// </remarks>
    private interface UnregisteredMarker;

    /// <summary>
    /// 插件管理面接口的最小空实现替身
    /// </summary>
    /// <remarks>
    /// 只实现接口要求的成员，运行面不重写而用默认回退。
    /// 写操作一律抛 <see cref="NotSupportedException" />。
    /// </remarks>
    /// <param name="installed">已安装记录，默认空</param>
    private sealed class MinimalAdministration(FurionPluginRecord? installed = null) : IFurionPluginAdministration
    {
        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => installed is null ? [] : [installed];

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => false;

        /// <inheritdoc />
        public bool IsActive(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => null;

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<FurionPluginHealthReport?> GetHealthAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginHealthReport>> CheckHealthAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginResidueReport> UnloadResidues => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<FurionPluginResidueReport?> GetUnloadResidueAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public IReadOnlyList<FurionAuthorTrustEntry> TrustedAuthors => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ApproveAuthorAsync(string fingerprint, string? label = null, string? approvedBy = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task RevokeAuthorAsync(string fingerprint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        IReadOnlyList<FurionPluginCleanupDeadLetter> IFurionPluginQuery.AbandonedCleanups => throw new NotSupportedException("The test registry does not expose cleanup dead letters.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetPublicPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose public prefixes.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetFrontendPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose frontend prefixes.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.UpgradeAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support upgrades.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.ReloadAsync(string pluginId, FurionReloadOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support reloads.");

        /// <inheritdoc />
        Task IFurionPluginLifecycleOperations.ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support license provisioning.");
    }

    /// <summary>
    /// 永远返回同一个租户的租户解析器替身
    /// </summary>
    /// <remarks>
    /// 固定返回标识为 acme 的租户，不读请求也不查库。
    /// 测试用它在租户中间件里稳定提供租户身份。
    /// </remarks>
    private sealed class FixedTenantResolver : IFurionTenantResolver
    {
        /// <inheritdoc />
        public ValueTask<FurionTenantIdentity?> ResolveAsync(FurionTenantResolveContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<FurionTenantIdentity?>(new FurionTenantIdentity("acme"));
    }

    /// <summary>
    /// 不支持切换的租户上下文替身
    /// </summary>
    /// <remarks>
    /// 所有成员返回空，限定键与限定路径原样返回，不进租户作用域。
    /// 测试验证租户上下文不可切换时请求照常续行。
    /// </remarks>
    private sealed class NonScopeTenant : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => null;

        /// <inheritdoc />
        public string? KeyPrefix => null;

        /// <inheritdoc />
        public string QualifyKey(string key) => key;

        /// <inheritdoc />
        public string QualifyPath(string path) => path;
    }

    /// <summary>
    /// 记录发出请求地址的假 HTTP 处理器
    /// </summary>
    /// <remarks>
    /// 把请求地址存进已到达的请求地址列表并返回空 JSON 的 200 响应。
    /// 测试用它验证路径越界的请求在发送前就被拒绝，列表保持空。
    /// </remarks>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        /// <summary>
        /// 已到达的请求地址
        /// </summary>
        public List<string> Requests { get; } = [];

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }

    /// <summary>
    /// 只注册在插件自有容器里的测试服务
    /// </summary>
    private sealed class DisposedPluginService;

    /// <summary>
    /// ASP.NET 框架基础服务的探针实现
    /// </summary>
    /// <remarks>
    /// 实现 <see cref="IClientErrorFactory" /> 并返回空，注册在宿主容器里。
    /// 测试用它验证插件受限视图对框架基础设施服务照常回退宿主。
    /// </remarks>
    private sealed class FrameworkSurfaceProbe : IClientErrorFactory
    {
        /// <inheritdoc />
        public IActionResult? GetClientError(ActionContext actionContext, IClientErrorActionResult errorResult) => null;
    }
}

/// <summary>
/// 插件自有运行时注册标记
/// </summary>
/// <remarks>
/// 携带一个字符串值，测试把它注册到插件运行面。
/// 端点探针读取注册值判断请求面是否回答插件自己的注册。
/// </remarks>
/// <param name="value">注册值</param>
public sealed class FurionRequestScopeMarker(string value)
{
    /// <summary>
    /// 注册值
    /// </summary>
    public string Value { get; } = value;
}
