// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.Extensions.Options;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 注册发现与看门狗的内存观测存储
/// </summary>
/// <remarks>
/// 看门狗发现插件调用超时。
/// 宿主可经依赖注入替换内置实现。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionStartupModule)])]
internal sealed class FurionObservabilityModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;

        services.AddOptions<FurionDiscoveryOptions>();
        services.Configure<FurionDiscoveryOptions>(context.Configuration.GetSection(FurionDefaults.DiscoveryConfigurationSectionName));
        services.TryAddSingleton(static serviceProvider => serviceProvider.GetRequiredService<IOptions<FurionDiscoveryOptions>>().Value);
        services.TryAddSingleton(static serviceProvider => new FurionDiscoveryStore(serviceProvider.GetRequiredService<FurionDiscoveryOptions>(), serviceProvider.GetService<TimeProvider>()));
        services.TryAddSingleton<IFurionDiscoveryStore>(static serviceProvider => serviceProvider.GetRequiredService<FurionDiscoveryStore>());

        services.AddOptions<FurionWatchdogOptions>();
        services.Configure<FurionWatchdogOptions>(context.Configuration.GetSection(FurionDefaults.WatchdogConfigurationSectionName));
        services.TryAddSingleton(static serviceProvider => serviceProvider.GetRequiredService<IOptions<FurionWatchdogOptions>>().Value);
        services.TryAddSingleton(static serviceProvider => new FurionWatchdogMonitorStore(serviceProvider.GetRequiredService<FurionWatchdogOptions>()));
        services.TryAddSingleton<IFurionWatchdogMonitorStore>(static serviceProvider => serviceProvider.GetRequiredService<FurionWatchdogMonitorStore>());

        services.TryAddSingleton(static serviceProvider => new FurionEvictionObserver(
            serviceProvider.GetService<ILogger<FurionEvictionObserver>>(),
            serviceProvider.GetService<TimeProvider>()));
        services.TryAddSingleton(serviceProvider =>
        {
            var observability = serviceProvider.GetRequiredService<FurionOptions>().Observability;
            return new FurionEventBuffer(
                observability.EventBufferMaxSize,
                serviceProvider.GetService<FurionEvictionObserver>(),
                observability.EventCaptureEnabled);
        });
        services.TryAddSingleton<IFurionEventBuffer>(static serviceProvider => serviceProvider.GetRequiredService<FurionEventBuffer>());
        services.TryAddSingleton(static serviceProvider => new FurionLogBuffer(
            serviceProvider.GetRequiredService<FurionOptions>().Observability.LogBufferMaxSize,
            serviceProvider.GetService<FurionEvictionObserver>()));
        services.TryAddSingleton<IFurionLogBuffer>(static serviceProvider => serviceProvider.GetRequiredService<FurionLogBuffer>());
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var dynamicServices = app.ApplicationServices.GetRequiredService<FurionDynamicServiceRegistry>();
        var eventBus = app.ApplicationServices.GetRequiredService<FurionEventBus>();

        app.ApplicationServices.GetService<FurionPluginAdministrationBoundary>()?.Register(
            FurionDefaults.BrainId,
            [typeof(IFurionEventBuffer).FullName!, typeof(IFurionLogBuffer).FullName!]);

        var tenant = app.ApplicationServices.GetService<IFurionTenant>();
        var securityLogger = app.ApplicationServices.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.Security);
        dynamicServices.Register(FurionDefaults.BrainId, new FurionPerConsumerRegistration(
            typeof(IFurionEventBus),
            consumer => new FurionOwnedEventBus(eventBus, consumer.ConsumerPluginId, tenant, securityLogger)));

        dynamicServices.Register(
            FurionDefaults.BrainId,
            ServiceDescriptor.Singleton(app.ApplicationServices.GetRequiredService<IFurionEventBuffer>()));
        dynamicServices.Register(
            FurionDefaults.BrainId,
            ServiceDescriptor.Singleton(app.ApplicationServices.GetRequiredService<IFurionLogBuffer>()));

        var brainOptions = app.ApplicationServices.GetRequiredService<FurionOptions>();

        var watchdogObservation = FurionWatchdogObservation.Attach(
            app.ApplicationServices.GetRequiredService<IFurionWatchdogMonitorStore>(),
            eventBus,
            app.ApplicationServices.GetService<TimeProvider>());
        app.ApplicationServices.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(watchdogObservation.Dispose);
        app.Use(async (_, next) =>
        {
            using var scope = watchdogObservation.BeginRequestScope();
            await next();
        });

        if (brainOptions.Observability.LogCaptureEnabled)
        {
            _ = AttachBufferLogger(
                app.ApplicationServices.GetRequiredService<ILoggerFactory>(),
                app.ApplicationServices.GetRequiredService<IHostApplicationLifetime>(),
                app.ApplicationServices.GetRequiredService<FurionLogBuffer>(),
                app.ApplicationServices.GetService<TimeProvider>(),
                app.ApplicationServices.GetService<FurionEvictionObserver>(),
                brainOptions.Observability);
        }
    }

    /// <summary>
    /// 挂载缓冲日志提供者并随宿主停止释放
    /// </summary>
    /// <remarks>
    /// 宿主停止时释放，末尾日志先写入缓冲。
    /// 释放等待上限 1 秒。
    /// 返回的提供者可重复释放。
    /// </remarks>
    /// <param name="loggerFactory">日志工厂</param>
    /// <param name="lifetime">宿主生命周期</param>
    /// <param name="buffer">日志缓冲</param>
    /// <param name="timeProvider">时钟，默认空，空时用系统时钟</param>
    /// <param name="eviction">逐出观测器，默认空，空时不记录逐出指标</param>
    /// <param name="observability">观测选项，默认空，空时保留全部日志</param>
    /// <returns>已挂上的缓冲日志提供者</returns>
    /// <exception cref="ArgumentNullException">任一必需参数为空时抛出</exception>
    internal static FurionBufferLoggerProvider AttachBufferLogger(ILoggerFactory loggerFactory, IHostApplicationLifetime lifetime, FurionLogBuffer buffer, TimeProvider? timeProvider = null, FurionEvictionObserver? eviction = null, FurionObservabilityOptions? observability = null)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(lifetime);
        ArgumentNullException.ThrowIfNull(buffer);
        var provider = new FurionBufferLoggerProvider(buffer, timeProvider, eviction,
            minimumLevel: observability?.LogCaptureMinimumLevel ?? LogLevel.Trace,
            categoryPrefixes: observability?.LogCaptureCategoryPrefixes);
        loggerFactory.AddProvider(provider);
        _ = lifetime.ApplicationStopped.Register(provider.Dispose);
        return provider;
    }
}
