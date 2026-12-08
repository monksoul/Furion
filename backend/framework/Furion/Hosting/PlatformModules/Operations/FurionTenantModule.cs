// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 让请求在租户上下文中执行
/// </summary>
/// <remarks>
/// 租户是同一套程序里互相隔离的一组数据与资源。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionAuthenticationModule)], Before = [typeof(FurionAuthenticationGateModule), typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionTenantModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;
        services.AddOptions<FurionTenantOptions>();
        services.Configure<FurionTenantOptions>(context.Configuration.GetSection(FurionDefaults.TenancyConfigurationSectionName));
        services.TryAddSingleton<FurionTenant>();
        services.TryAddSingleton<IFurionTenant>(static serviceProvider => serviceProvider.GetRequiredService<FurionTenant>());
        services.TryAddSingleton<IFurionTenantResolver, FurionDefaultTenantResolver>();
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">注册的租户不是内置实现时抛出</exception>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        _ = context.App.ApplicationServices.GetRequiredService<IOptions<FurionTenantOptions>>().Value;
        var tenant = context.App.ApplicationServices.GetRequiredService<IFurionTenant>();
        if (tenant is not IFurionTenantScope)
        {
            throw new InvalidOperationException("The registered IFurionTenant must be Furion's built-in tenant implementation because request-scoped switching requires the internal tenant scope. Customize tenant resolution through IFurionTenantResolver instead.");
        }

        var dynamicServices = context.App.ApplicationServices.GetRequiredService<FurionDynamicServiceRegistry>();
        dynamicServices.Register(
            FurionDefaults.BrainId,
            ServiceDescriptor.Singleton(tenant));

        context.App.UseMiddleware<FurionTenantMiddleware>();
    }
}
