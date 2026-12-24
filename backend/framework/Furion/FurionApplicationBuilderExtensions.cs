// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Development;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Furion;

/// <summary>
/// Furion 接入原生宿主的扩展方法
/// </summary>
/// <remarks>
/// <c>AddFurion</c> 与 <c>UseFurion</c> 都幂等，重复调用只第一次生效。
/// </remarks>
public static class FurionApplicationBuilderExtensions
{
    /// <summary>
    /// <c>UseFurion</c> 幂等标记在应用构建器属性里的键名
    /// </summary>
    internal const string UseFurionMarkerPropertyKey = "Furion.UseFurion.Marker";

    /// <summary>
    /// 注册大脑服务并装配模块图
    /// </summary>
    /// <param name="builder">原生宿主构建器</param>
    /// <returns>宿主构建器</returns>
    /// <exception cref="ArgumentNullException">宿主构建器为空时抛出</exception>
    /// <exception cref="NotSupportedException">宿主缺少服务器服务时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    /// <exception cref="FurionModuleException">模块图发现、排序或装配失败时抛出</exception>
    [RequiresAssemblyFiles("Furion loads plugin assemblies from disk at runtime; single-file deployment is not supported.")]
    [RequiresDynamicCode("Furion instantiates plugins through reflection and expression trees; Native AOT is not supported.")]
    public static WebApplicationBuilder AddFurion(this WebApplicationBuilder builder) => builder.AddFurion(null);

    /// <summary>
    /// 注册大脑服务并装配模块图
    /// </summary>
    /// <remarks>
    /// 重复调用只第一次生效。
    /// 配置回调在宿主配置节 <c>Furion</c> 之后生效，可覆盖已有值。
    /// 调用前已注册的大脑服务会保留，装配失败时本次新增的服务会移除。
    /// </remarks>
    /// <param name="builder">原生宿主构建器</param>
    /// <param name="configure">大脑配置</param>
    /// <returns>宿主构建器</returns>
    /// <exception cref="ArgumentNullException">宿主构建器为空时抛出</exception>
    /// <exception cref="NotSupportedException">宿主缺少服务器服务时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    /// <exception cref="FurionModuleException">模块图发现、排序或装配失败时抛出</exception>
    [RequiresAssemblyFiles("Furion loads plugin assemblies from disk at runtime; single-file deployment is not supported.")]
    [RequiresDynamicCode("Furion instantiates plugins through reflection and expression trees; Native AOT is not supported.")]
    public static WebApplicationBuilder AddFurion(this WebApplicationBuilder builder, Action<FurionOptions>? configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddFurion(configure, new FurionModuleSeed(builder));
        return builder;
    }

    /// <summary>
    /// 注册大脑服务并装配模块图
    /// </summary>
    /// <param name="services">宿主服务集合</param>
    /// <param name="configure">大脑配置</param>
    /// <param name="seed">模块引擎种子，无宿主构建器的入口为空</param>
    /// <returns>服务集合</returns>
    /// <exception cref="ArgumentNullException">服务集合为空时抛出</exception>
    /// <exception cref="NotSupportedException">宿主缺少服务器服务时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    /// <exception cref="FurionModuleException">模块图发现、排序或装配失败时抛出</exception>
    internal static IServiceCollection AddFurion(this IServiceCollection services, Action<FurionOptions>? configure, FurionModuleSeed? seed)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(FurionBrainMarker)))
        {
            seed?.Dispose();
            return services;
        }

        var initialCount = services.Count;
        try
        {
            return AddFurionCore(services, configure, seed);
        }
        catch
        {
            seed?.Dispose();
            while (services.Count > initialCount)
            {
                services.RemoveAt(services.Count - 1);
            }

            throw;
        }
    }

    /// <summary>
    /// 注册大脑服务并装配模块图
    /// </summary>
    /// <param name="services">宿主服务集合</param>
    /// <param name="configure">大脑配置</param>
    /// <param name="seed">模块引擎种子，无宿主构建器的入口为空</param>
    /// <returns>服务集合</returns>
    /// <exception cref="NotSupportedException">宿主缺少服务器服务时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    /// <exception cref="FurionModuleException">模块图发现、排序或装配失败时抛出</exception>
    private static IServiceCollection AddFurionCore(IServiceCollection services, Action<FurionOptions>? configure, FurionModuleSeed? seed)
    {
        if (seed?.Builder.Configuration is IConfigurationBuilder configurationBuilder &&
            !configurationBuilder.Sources.Any(static source => source is FurionConfigurationSource))
        {
            configurationBuilder.AddFurionConfiguration();
        }
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(IWebHostEnvironment)) && !services.Any(static descriptor => descriptor.ServiceType == typeof(IServer)))
        {
            throw new NotSupportedException("Furion requires WebApplication.CreateBuilder; WebApplication.CreateSlimBuilder is supported as well. WebApplication.CreateEmptyBuilder lacks the host server and routing services the brain assembles unconditionally, so switch to WebApplication.CreateBuilder instead.");
        }

        var options = new FurionOptions();
        (seed?.Builder?.Configuration ?? FurionHostConfiguration.ResolveConfiguration(services)).GetSection(FurionDefaults.ConfigurationSectionName).Bind(options);
        configure?.Invoke(options);
        options.Validate();

        services.TryAddSingleton(options.Controllers);
        services.TryAddSingleton(options.Modules);
        AddFrozenOptions(services, options);
        AddFrozenOptions(services, options.Controllers);
        AddFrozenOptions(services, options.Modules);
        AddFrozenOptions(services, options.PluginHost);
        AddFrozenOptions(services, options.CacheEviction);
        AddFrozenOptions(services, options.RequestSecurity);
        AddFrozenOptions(services, options.PluginCall);
        AddFrozenOptions(services, options.Observability);

        services.TryAddSingleton(options);
        services.TryAddSingleton(options.PluginHost);
        services.TryAddSingleton(options.CacheEviction);
        services.TryAddSingleton(options.RequestSecurity);
        services.TryAddSingleton(options.PluginCall);
        services.TryAddSingleton(options.Observability);
        if (!services.Any(static descriptor => descriptor.ServiceType == typeof(IConfiguration)))
        {
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        }
        services.AddSingleton(new FurionDeveloperPluginResolutionCache());
        FurionModuleAssembler.RunServicePhase(services, options, seed);
        services.TryAddSingleton<FurionBrainMarker>();
        return services;
    }

    /// <summary>
    /// 注册选项的三种注入方式
    /// </summary>
    /// <remarks>
    /// 选项在装配期冻结，冻结后不随配置源变化，也不接受再配置。
    /// 三个视图共用同一个实例，各注入点读到同一个值。
    /// 宿主登记原生 Configure 或 PostConfigure 时首次读取即抛出。
    /// </remarks>
    /// <typeparam name="T">选项类型</typeparam>
    /// <param name="services">服务集合</param>
    /// <param name="value">已冻结的选项实例</param>
    private static void AddFrozenOptions<T>(IServiceCollection services, T value)
        where T : class
    {
        services.TryAddSingleton(sp => new FurionFrozenOptions<T>(value, sp));
        services.TryAddSingleton<IOptionsMonitor<T>>(static sp => sp.GetRequiredService<FurionFrozenOptions<T>>());
        services.TryAddSingleton<IOptions<T>>(static sp => sp.GetRequiredService<FurionFrozenOptions<T>>());
        services.TryAddScoped<IOptionsSnapshot<T>>(static sp => sp.GetRequiredService<FurionFrozenOptions<T>>());
    }

    /// <summary>
    /// 挂载大脑管道与端点
    /// </summary>
    /// <remarks>
    /// 重复调用直接返回原应用，不会重复挂载管道。
    /// 应用期装配失败时不置幂等标记，重试仍会执行装配。
    /// </remarks>
    /// <param name="app">宿主 Web 应用</param>
    /// <returns>宿主 Web 应用</returns>
    /// <exception cref="ArgumentNullException">宿主 Web 应用为空时抛出</exception>
    /// <exception cref="FurionModuleException">应用期模块装配失败时抛出</exception>
    [RequiresAssemblyFiles("Furion loads plugin assemblies from disk at runtime; single-file deployment is not supported.")]
    [RequiresDynamicCode("Furion instantiates plugins through reflection and expression trees; Native AOT is not supported.")]
    public static WebApplication UseFurion(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Services.GetService<FurionModuleComposition>() is null)
        {
            throw new InvalidOperationException("Furion is not configured on this host; call builder.AddFurion() before app.UseFurion().");
        }

        var properties = ((IApplicationBuilder)app).Properties;
        if (properties.ContainsKey(UseFurionMarkerPropertyKey))
        {
            return app;
        }

        FurionModuleAssembler.RunAppPhase(app);
        app.Services.GetService<FurionRootRouteTable>()?.SetSources([.. ((IEndpointRouteBuilder)app).DataSources]);
        properties[UseFurionMarkerPropertyKey] = new object();
        return app;
    }
}
