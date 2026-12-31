// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Modules.Activation;
using Furion.Plugins.Feeds;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Manifest.Localization;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Scanning;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;
using Furion.Web.Frontend;
using Furion.Web.Pipeline;
using Microsoft.Extensions.Options;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 注册框架的核心服务
/// </summary>
/// <remarks>
/// 宿主已注册的服务优先，本模块不覆盖。
/// 插件互调命名客户端不跟随重定向。
/// 调用方标识、租户与签名头只随本次请求发出。
/// </remarks>
[FurionModule(Before = [typeof(FurionStartupModule)])]
internal sealed class FurionCoreServicesModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;

        services.TryAddSingleton(TimeProvider.System);
        services.AddProblemDetails();
        services.TryAddSingleton<FurionRootRouteTable>();
        services.TryAddTransient<FurionPluginCallRetryHandler>();
        services.AddHttpClient(FurionDefaults.PluginEndpointClientName)
            .AddHttpMessageHandler<FurionPluginCallRetryHandler>()
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddHttpClient(FurionDefaults.PluginFeedHttpClientName, static client => client.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
                AutomaticDecompression = DecompressionMethods.All
            });

        services.TryAddSingleton<FurionEventBus>();
        services.TryAddSingleton<IFurionEventBus>(static serviceProvider => serviceProvider.GetRequiredService<FurionEventBus>());
        services.AddOptions<FurionEventOptions>();
        services.Configure<FurionEventOptions>(context.Configuration.GetSection(FurionDefaults.EventsConfigurationSectionName));
        services.TryAddSingleton(static serviceProvider =>
        {
            var eventOptions = serviceProvider.GetRequiredService<IOptions<FurionEventOptions>>().Value;
            eventOptions.Validate();
            return eventOptions;
        });

        services.TryAddSingleton<IFurionPackageSignature, FurionPackageSignatureProtocol>();
        services.TryAddSingleton<IFurionPackageTrustStore, FurionPackageTrustStore>();

        services.TryAddSingleton<FurionExternalProcessHost>();
        services.TryAddSingleton<IFurionProcessIoObservation, FurionProcessIoProbe>();
        services.TryAddSingleton<IFurionProcessRuntimeObservation, FurionProcessRuntimeObservation>();
        services.AddHttpClient(FurionExternalProcessProxyDefaults.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false });

        services.TryAddSingleton<FurionCrossPluginResolver>();
        services.TryAddSingleton<FurionPluginCallKey>();
        services.TryAddSingleton<FurionPluginCallDepth>();
        services.TryAddSingleton<FurionPluginRequestTracker>();
        services.TryAddSingleton<FurionPluginPipelineTable>();
        services.TryAddSingleton<IFurionPluginIdentityProvider, FurionPluginIdentityProvider>();
        services.TryAddSingleton<FurionPendingLedger>();
        services.TryAddSingleton<FurionPluginReclaimer>();
        services.TryAddSingleton<FurionPluginResidueDiagnoser>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionEventSubscriptionResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionEndpointResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionDynamicServiceResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionInFlightRequestResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionHealthCheckResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionDiscoverySourceResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionRuntimeResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionStaticCacheResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionApiDescriptionResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionApplicationPartResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionAuthenticationResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionHostCacheResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionArrayPoolResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionJsonResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionDiagnosticsListenerResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionStaticCallbacksResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionEventListenersResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionMetricsResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionMemoryCacheResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionNonCollectibleLoadResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionNativeLibraryResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionSelfInitiatedRetirementResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionTraceListenerResidueProbe>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionPluginResidueProbe, FurionAppContextDataResidueProbe>());
        services.TryAddSingleton<FurionPluginAdministrationBoundary>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionJsonCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionActivatorUtilitiesCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionMetricsCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionDataAnnotationsCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionEntityFrameworkCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionJsonNetCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionStaticCallbackAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionEventListenerCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionDiagnosticsListenerCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionStaticCacheSweepAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionHostCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionMemoryCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionArrayPoolCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionTraceListenerCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionAppContextDataCacheAnchor>());
        services.TryAddSingleton<IFurionPluginRegistry>(static serviceProvider => new FurionPluginRegistry(
            new FurionPluginRegistryCore(
                serviceProvider.GetRequiredService<IFurionPluginStore>(),
                serviceProvider.GetRequiredService<IFurionPluginStorage>(),
                serviceProvider.GetRequiredService<IFurionPluginHost>(),
                serviceProvider.GetRequiredService<FurionEventBus>(),
                serviceProvider.GetRequiredService<IHostEnvironment>(),
                serviceProvider.GetRequiredService<FurionOptions>(),
                serviceProvider.GetRequiredService<FurionPendingLedger>(),
                serviceProvider.GetRequiredService<ILogger<FurionPluginRegistry>>(),
                serviceProvider.GetService<TimeProvider>(),
                serviceProvider.GetRequiredService<FurionPluginReclaimer>()),
            new FurionPluginRegistryIntegrations(
                serviceProvider.GetRequiredService<IFurionPackageSignature>(),
                serviceProvider.GetService<FurionExternalProcessHost>(),
                serviceProvider.GetService<IFurionPluginCatalog>(),
                serviceProvider.GetService<FurionPluginResidueDiagnoser>(),
                serviceProvider.GetService<IFurionPackageTrustStore>(),
                serviceProvider)));
        services.TryAddSingleton<IFurionPluginAdministration, FurionPluginAdministration>();
        services.TryAddSingleton<IFurionPluginFeedAdministration>(static serviceProvider => new FurionPluginFeedAdministration(
            serviceProvider.GetRequiredService<FurionOptions>(),
            serviceProvider.GetRequiredService<IHostEnvironment>(),
            serviceProvider.GetRequiredService<IHttpClientFactory>(),
            serviceProvider.GetRequiredService<ILogger<FurionPluginFeedAdministration>>(),
            serviceProvider.GetService<TimeProvider>()));
        services.TryAddSingleton<IFurionPluginLifecycleAdministration>(static serviceProvider => serviceProvider.GetRequiredService<IFurionPluginAdministration>());
        services.TryAddSingleton<IFurionPluginQuery>(static serviceProvider => serviceProvider.GetRequiredService<IFurionPluginAdministration>());
        services.TryAddSingleton<IFurionPluginLifecycleOperations>(static serviceProvider => serviceProvider.GetRequiredService<IFurionPluginAdministration>());
        services.TryAddSingleton<IFurionPluginRuntimeObservationAdministration>(static serviceProvider => serviceProvider.GetRequiredService<IFurionPluginAdministration>());
        services.TryAddSingleton<IFurionPluginTrustAdministration>(static serviceProvider => serviceProvider.GetRequiredService<IFurionPluginAdministration>());
        services.TryAddSingleton<IFurionPluginProcessObservation>(static serviceProvider => new FurionPluginProcessObservation(serviceProvider.GetService<FurionExternalProcessHost>()));
        services.TryAddSingleton<IFurionPluginStore, FurionFileSystemPluginStore>();
        services.TryAddSingleton<IFurionPluginStorage, FurionFileSystemPluginStorage>();
        services.TryAddSingleton<FurionPluginRuntimeHost>();
        services.TryAddSingleton<IFurionPluginHost>(static serviceProvider => serviceProvider.GetRequiredService<FurionPluginRuntimeHost>());
        services.TryAddSingleton<IFurionManifestLocalizer, FurionManifestLocalizer>();
        services.AddHttpContextAccessor();
        services.TryAddSingleton(new FurionHostServiceLifetimes(services));
        services.TryAddSingleton<FurionDynamicServiceRegistry>();
        services.TryAddSingleton<IFurionHostProcessControl, FurionSystemHostProcessControl>();
        services.TryAddSingleton<IFurionHostLifecycle, FurionHostLifecycle>();
        services.TryAddSingleton(static serviceProvider => new FurionDiscoveryHub(serviceProvider.GetService<FurionEventBus>(), serviceProvider.GetService<IFurionDiscoveryStore>(), serviceProvider.GetService<ILogger<FurionDiscoveryHub>>(), serviceProvider.GetService<TimeProvider>(), serviceProvider.GetRequiredService<FurionOptions>()));
        services.TryAddSingleton<IFurionPluginTypeScanner, FurionPluginTypeScanner>();
        services.TryAddSingleton<IFurionConfigurationWriter>(static serviceProvider => new FurionConfigurationWriter(serviceProvider.GetService<IConfiguration>(), FurionDefaults.BrainId, string.Empty));
        services.TryAddSingleton<IFurionConfigurationAdministration>(static serviceProvider => new FurionConfigurationAdministration(serviceProvider.GetService<IConfiguration>(), serviceProvider.GetService<ILogger<FurionConfigurationAdministration>>()));
        services.TryAddSingleton<IFurionPluginConfigurationAdministration>(static serviceProvider => new FurionPluginConfigurationAdministration(serviceProvider.GetService<IConfiguration>(), serviceProvider.GetService<ILogger<FurionPluginConfigurationAdministration>>()));
        services.TryAddSingleton(static serviceProvider => new FurionFrontendScriptCatalog(serviceProvider.GetService<IConfiguration>(), serviceProvider.GetService<FurionEventBus>(), serviceProvider, serviceProvider.GetService<ILogger<FurionFrontendScriptCatalog>>()));
        services.TryAddSingleton<IFurionFrontendScriptAdministration>(static serviceProvider => new FurionFrontendScriptAdministration(serviceProvider.GetService<IConfiguration>(), serviceProvider.GetService<ILogger<FurionFrontendScriptAdministration>>()));
        services.TryAddSingleton<FurionFrontendScriptReleaser>();
    }

    /// <inheritdoc />
    /// <remarks>
    /// 插件经跨插件解析取用类型扫描服务。
    /// </remarks>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var root = context.App.ApplicationServices;
        var dynamicServices = root.GetRequiredService<FurionDynamicServiceRegistry>();

        dynamicServices.Register(
            FurionDefaults.BrainId,
            ServiceDescriptor.Singleton(root.GetRequiredService<IFurionPluginTypeScanner>()));
    }
}
