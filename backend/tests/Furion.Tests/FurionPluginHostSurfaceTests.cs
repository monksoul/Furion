// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.DependencyInjection;
using Furion.Plugins.Registry;
using Furion.Web.SignalR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 插件登记宿主管道服务时的拒绝行为测试
/// </summary>
/// <remarks>
/// 登记期哨兵清单取自生产边界的硬拒绝清单。
/// 已支持的宿主服务面不被误伤。
/// 实现 IFurionPluginOptions 的选项包装对插件可见。
/// </remarks>
public sealed class FurionPluginHostSurfaceTests
{
    /// <summary>
    /// 登记期哨兵类型清单，取生产边界的硬拒绝清单唯一来源
    /// </summary>
    public static IEnumerable<Type> HostPipelineSentinels
    {
        get
        {
            var data = new List<Type>();
            foreach (var serviceType in FurionHostSurfaceBoundary.RejectedServiceTypes)
            {
                data.Add(serviceType);
            }

            return data;
        }
    }

    /// <summary>
    /// 验证每个宿主面管线哨兵类型在登记期按稳定错误码被拒
    /// </summary>
    /// <param name="serviceType">哨兵服务类型</param>
    [Test]
    [MethodDataSource(nameof(HostPipelineSentinels))]
    public async Task Register_HostPipelineService_IsRejected(Type serviceType)
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);

        var exception = (await Assert.That(() => registry.Register("demo", ServiceDescriptor.Singleton(serviceType, _ => new object()))).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.HostPipelineServiceForbiddenCode);
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.Message).Contains(serviceType.Name);
        await Assert.That(exception.Message).DoesNotContain("Version=");
        await Assert.That(registry.IsSealed("demo")).IsFalse();
        await Assert.That(registry.CountPlugin("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证插件调用 AddControllers 带入的宿主面服务整批被拒
    /// </summary>
    [Test]
    public async Task Register_AddControllers_IsRejected()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddControllers();

        var exception = (await Assert.That(() =>
        {
            foreach (var descriptor in services)
            {
                registry.Register("demo", descriptor);
            }
        }).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.HostPipelineServiceForbiddenCode);
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.Message).Contains("pipeline service");
        await Assert.That(exception.Message).Contains("IFurionModulePipeline");
    }

    /// <summary>
    /// 验证宿主面管线服务拒绝对泛型服务类型渲染短名且错误码不变
    /// </summary>
    [Test]
    public async Task Register_GenericHostPipelineService_MessageUsesShortTypeName()
    {
        var exception = FurionPluginOperationException.HostPipelineServiceForbidden("demo", typeof(IConfigureOptions<MvcOptions>));

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.HostPipelineServiceForbiddenCode);
        await Assert.That(exception.Message).Contains("IConfigureOptions<MvcOptions>");
        await Assert.That(exception.Message).DoesNotContain("Version=");
        await Assert.That(exception.Message).DoesNotContain("PublicKeyToken");
    }

    /// <summary>
    /// 验证 AddHostedService 登记的托管服务仍可登记
    /// </summary>
    [Test]
    public async Task Register_AddHostedService_IsAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddHostedService<HostSurfaceProbeHostedService>();

        RegisterAll(registry, services);

        var hostedService = registry.GetPluginService("demo", typeof(IHostedService)) as IHostedService;
        await Assert.That(hostedService).IsTypeOf<HostSurfaceProbeHostedService>();
        await hostedService!.StartAsync(CancellationToken.None);
        await hostedService.StopAsync(CancellationToken.None);
    }

    /// <summary>
    /// 验证 AddSignalR 带入的路由与授权基础服务仍可登记
    /// </summary>
    [Test]
    public async Task Register_AddSignalR_IsAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddSignalR();
        services.AddAuthorization(static options => options.AddPolicy("probe", static policy => policy.RequireAssertion(static _ => true)));

        RegisterAll(registry, services);

        var authorizationService = registry.GetPluginService("demo", typeof(IAuthorizationService)) as IAuthorizationService;
        await Assert.That(authorizationService).IsNotNull();
        var authorizationResult = await authorizationService!.AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity("signalr-probe")), resource: null, policyName: "probe");
        await Assert.That(authorizationResult.Succeeded).IsTrue();
    }

    /// <summary>
    /// 验证大脑为插件登记的 hub 选项配置仍可登记
    /// </summary>
    [Test]
    public async Task Register_HubOptionsSetup_IsAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        FurionHubAuthorizationSetup.Register(services, "demo", host);

        RegisterAll(registry, services);

        var configureOptions = registry.GetPluginService("demo", typeof(IConfigureOptions<HubOptions>)) as IConfigureOptions<HubOptions>;
        await Assert.That(configureOptions).IsNotNull();
        var hubOptions = new HubOptions();
        configureOptions!.Configure(hubOptions);
        var filters = await ReadHubFilters(hubOptions);
        await Assert.That(filters).Count().IsEqualTo(1);
        await Assert.That(filters[0]).IsTypeOf<FurionHubInvocationAuthorizationFilter>();
    }

    /// <summary>
    /// 验证 AddOptions 注册插件自有选项仍可登记
    /// </summary>
    [Test]
    public async Task Register_AddOptions_IsAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddOptions<HostSurfaceProbeOptions>().Configure(static options => options.Name = "probe");

        RegisterAll(registry, services);

        var options = registry.GetPluginService("demo", typeof(IOptions<HostSurfaceProbeOptions>)) as IOptions<HostSurfaceProbeOptions>;
        await Assert.That(options).IsNotNull();
        await Assert.That(options!.Value.Name).IsEqualTo("probe");
    }

    /// <summary>
    /// 验证普通服务注册仍可登记
    /// </summary>
    [Test]
    public async Task Register_PlainServices_AreAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddSingleton<HostSurfaceProbeService>();
        services.TryAddScoped<IHostSurfaceProbeContract, HostSurfaceProbeService>();

        RegisterAll(registry, services);

        await Assert.That(registry.GetPluginService("demo", typeof(HostSurfaceProbeService))).IsNotNull();
    }

    /// <summary>
    /// 验证按消费方隔离的服务注册仍可登记
    /// </summary>
    [Test]
    public async Task Register_AddPerConsumer_IsAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddPerConsumer<IHostSurfaceProbeContract>(static _ => new HostSurfaceProbeService());

        RegisterAll(registry, services);

        await Assert.That(registry.IsPerConsumer(typeof(IHostSurfaceProbeContract))).IsTrue();
    }

    /// <summary>
    /// 验证第三方文档库带入的选项配置仍可登记
    /// </summary>
    /// <remarks>
    /// 插件在容器内挂 Swashbuckle 这类文档库时，库会注册宿主面选项配置。
    /// 选项配置类型不作登记期哨兵，显式宿主面调用由源码门禁拦截。
    /// </remarks>
    [Test]
    public async Task Register_LibraryOptionConfiguration_IsAccepted()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.Configure<MvcOptions>(static _ => { });

        RegisterAll(registry, services);

        await Assert.That(registry.GetPluginService("demo", typeof(IConfigureOptions<MvcOptions>))).IsNotNull();
    }

    /// <summary>
    /// 验证插件受限视图不会读到宿主登记的大脑选项包装
    /// </summary>
    /// <remarks>
    /// 大脑选项是宿主装配期配置，插件只能读自己的配置节与自己的选项。
    /// </remarks>
    [Test]
    public async Task PluginServiceView_BlocksHostRegisteredFurionOptionsWrappers()
    {
        using var host = new ServiceCollection()
            .AddOptions<FurionControllerOptions>()
            .Configure(static options =>
            {
                options.ControllerRouteTemplate = "api/[controller]";
                options.SetVerb("Fetch", "GET");
            })
            .Services
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), host);

        var options = view.GetService(typeof(IOptions<FurionControllerOptions>)) as IOptions<FurionControllerOptions>;
        var snapshot = view.GetService(typeof(IOptionsSnapshot<FurionControllerOptions>)) as IOptionsSnapshot<FurionControllerOptions>;
        var monitor = view.GetService(typeof(IOptionsMonitor<FurionControllerOptions>)) as IOptionsMonitor<FurionControllerOptions>;

        await Assert.That(options).IsNull();
        await Assert.That(snapshot).IsNull();
        await Assert.That(monitor).IsNull();
    }

    /// <summary>
    /// 验证插件为框架选项登记过配置时读到自己的值而不是宿主生效值
    /// </summary>
    /// <remarks>
    /// 框架选项包装默认回退宿主，插件自己 AddOptions 配置过该类型时必须读插件容器的值。
    /// 用一个未被宿主面收口的框架选项类型验证同一段解析逻辑。
    /// </remarks>
    [Test]
    public async Task PluginServiceView_ReadsPluginConfiguredFrameworkOptions()
    {
        using var host = new ServiceCollection().AddLogging().AddOptions<MemoryCacheOptions>().Configure(static options => options.SizeLimit = 64).Services.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddOptions<MemoryCacheOptions>().Configure(static options => options.SizeLimit = 128);
        RegisterAll(registry, services);
        using var pluginScope = registry.GetPluginProvider("demo").CreateScope();
        var view = new FurionPluginServiceScope("demo", () => pluginScope.ServiceProvider, host);

        var options = view.GetService(typeof(IOptions<MemoryCacheOptions>)) as IOptions<MemoryCacheOptions>;
        var snapshot = view.GetService(typeof(IOptionsSnapshot<MemoryCacheOptions>)) as IOptionsSnapshot<MemoryCacheOptions>;

        await Assert.That(options).IsNotNull();
        await Assert.That(options!.Value.SizeLimit).IsEqualTo(128);
        await Assert.That(snapshot).IsNotNull();
        await Assert.That(snapshot!.Value.SizeLimit).IsEqualTo(128);
    }

    /// <summary>
    /// 验证插件未配置框架选项时仍读宿主生效值
    /// </summary>
    [Test]
    public async Task PluginServiceView_ReadsHostFrameworkOptionsWhenPluginHasNoConfiguration()
    {
        using var host = new ServiceCollection().AddLogging().AddOptions<MemoryCacheOptions>().Configure(static options => options.SizeLimit = 64).Services.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), host);

        var options = view.GetService(typeof(IOptions<MemoryCacheOptions>)) as IOptions<MemoryCacheOptions>;

        await Assert.That(options).IsNotNull();
        await Assert.That(options!.Value.SizeLimit).IsEqualTo(64);
    }

    /// <summary>
    /// 验证宿主未登记插件选项包装时仍回落插件自有容器
    /// </summary>
    [Test]
    public async Task PluginServiceView_FallsBackToPluginOwnOptionsWhenHostMissing()
    {
        using var host = new ServiceCollection().AddLogging().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var services = new ServiceCollection();
        services.AddOptions<HostSurfaceProbeOptions>().Configure(static options => options.Name = "own");
        RegisterAll(registry, services);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), host);

        var options = view.GetService(typeof(IOptions<HostSurfaceProbeOptions>)) as IOptions<HostSurfaceProbeOptions>;

        await Assert.That(options).IsNotNull();
        await Assert.That(options!.Value.Name).IsEqualTo("own");
    }

    /// <summary>
    /// 验证大脑控制面选项包装仍不回退宿主
    /// </summary>
    [Test]
    public async Task PluginServiceView_BlocksFurionOptionsWrapper()
    {
        using var host = new ServiceCollection()
            .AddSingleton<IOptions<FurionOptions>>(Options.Create(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DataDirectory = "host-only-directory",
                },
            }))
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(host);
        var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), host);

        await Assert.That(view.GetService(typeof(IOptions<FurionOptions>))).IsNull();
        await Assert.That(view.GetService(typeof(IOptionsSnapshot<FurionOptions>))).IsNull();
        await Assert.That(view.GetService(typeof(FurionOptions))).IsNull();
    }

    /// <summary>
    /// 读取 hub 选项里的过滤器清单
    /// </summary>
    /// <remarks>
    /// 过滤器清单为框架内部属性，测试经反射读取。
    /// </remarks>
    /// <param name="options">hub 选项</param>
    /// <returns>过滤器清单</returns>
    private static async Task<List<IHubFilter>> ReadHubFilters(HubOptions options)
    {
        var property = typeof(HubOptions).GetProperty("HubFilters", BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(property).IsNotNull();
        return (List<IHubFilter>)property!.GetValue(options)!;
    }

    /// <summary>
    /// 逐个登记服务集合中的描述符
    /// </summary>
    /// <param name="registry">动态服务注册表</param>
    /// <param name="services">插件服务集合</param>
    private static void RegisterAll(FurionDynamicServiceRegistry registry, ServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(FurionPerConsumerRegistration)
                && descriptor.ImplementationInstance is FurionPerConsumerRegistration perConsumer)
            {
                registry.Register("demo", perConsumer);
                continue;
            }

            registry.Register("demo", descriptor);
        }
    }

    /// <summary>
    /// 测试用托管服务占位
    /// </summary>
    /// <remarks>
    /// StartAsync 与 StopAsync 直接返回完成任务，不做任何事。
    /// 用来验证 AddHostedService 登记的托管服务在插件动态注册里不被拒。
    /// </remarks>
    private sealed class HostSurfaceProbeHostedService : IHostedService
    {
        /// <inheritdoc />
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>
/// 探针选项，验证插件自有选项在插件容器内解析
/// </summary>
/// <remarks>
/// 选项必须由插件自己的容器绑定，宿主容器不参与插件选项解析。
/// </remarks>
public sealed class HostSurfaceProbeOptions
{
    /// <summary>
    /// 选项名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// 探针用的空接口
/// </summary>
/// <remarks>
/// 只作服务类型占位，不声明任何成员。
/// </remarks>
public interface IHostSurfaceProbeContract;

/// <summary>
/// 探针服务实现
/// </summary>
/// <remarks>
/// 实现 IHostSurfaceProbeContract，不写任何方法。
/// </remarks>
public sealed class HostSurfaceProbeService : IHostSurfaceProbeContract;
