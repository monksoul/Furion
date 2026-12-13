// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 注册框架自带认证方案与授权策略
/// </summary>
/// <remarks>
/// 注册 FurionBearer 与 Furion.Provider 认证方案、Furion 授权策略。
/// 不改动宿主默认认证方案，插件端点上的裸 Authorize 使用 FurionBearer 方案。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionPluginCallModule), typeof(FurionCoreServicesModule), typeof(FurionRequestServicesModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionAuthenticationModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;
        services.AddAuthentication()
            .AddScheme<FurionBearerOptions, FurionBearerAuthenticationHandler>(FurionDefaults.BearerAuthenticationScheme, _ => { })
            .AddScheme<FurionProviderAuthenticationOptions, FurionProviderAuthenticationHandler>(FurionDefaults.ProviderAuthenticationScheme, _ => { });
        services.AddAuthorizationBuilder()
            .AddPolicy(FurionDefaults.FurionPolicyName, builder => builder
                .AddAuthenticationSchemes(FurionDefaults.BearerAuthenticationScheme)
                .AddRequirements(FurionAuthorizationRequirement.Instance));
        services.AddSingleton<IAuthorizationHandler, FurionAuthorizationHandler>();
        var hostResultHandler = services.LastOrDefault(static descriptor => descriptor.ServiceType == typeof(IAuthorizationMiddlewareResultHandler));
        if (hostResultHandler is not null)
        {
            services.Remove(hostResultHandler);
        }

        services.AddSingleton<IAuthorizationMiddlewareResultHandler>(serviceProvider => new FurionAuthorizationMiddlewareResultHandler(
            hostResultHandler is null ? null : ResolveAuthorizationResultHandler(hostResultHandler, serviceProvider),
            serviceProvider.GetService<FurionOptions>()));
        services.TryAddScoped<FurionAuthenticationGrantAccessor>();
        services.TryAddScoped<IFurionAuthenticationGrantAccessor>(static provider => provider.GetRequiredService<FurionAuthenticationGrantAccessor>());
    }

    /// <summary>
    /// 从服务描述符还原宿主的授权拒绝处理器
    /// </summary>
    /// <param name="descriptor">宿主注册描述符</param>
    /// <param name="serviceProvider">服务提供程序</param>
    /// <returns>宿主处理器实例</returns>
    private static IAuthorizationMiddlewareResultHandler ResolveAuthorizationResultHandler(ServiceDescriptor descriptor, IServiceProvider serviceProvider)
    {
        if (descriptor.ImplementationInstance is IAuthorizationMiddlewareResultHandler instance)
        {
            return instance;
        }

        if (descriptor.ImplementationFactory is not null)
        {
            return (IAuthorizationMiddlewareResultHandler)descriptor.ImplementationFactory(serviceProvider);
        }

        return (IAuthorizationMiddlewareResultHandler)ActivatorUtilities.CreateInstance(serviceProvider, descriptor.ImplementationType!);
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseAuthentication();
        context.App.UseMiddleware<FurionPluginRequestTrackingMiddleware>();
    }
}
