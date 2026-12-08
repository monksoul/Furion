// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Pages;
using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 接入 MVC 与 Razor 视图管线
/// </summary>
/// <remarks>
/// 插件程序集里的控制器与预编译视图一并登记。
/// 链接生成、文件版本与重定向按当前请求的插件隔离。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)])]
internal sealed class FurionControllersSetupModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;
        services.TryAddSingleton<FurionActionDescriptorChangeProvider>();
        services.TryAddSingleton<IActionDescriptorChangeProvider>(static serviceProvider => serviceProvider.GetRequiredService<FurionActionDescriptorChangeProvider>());

        services.AddControllersWithViews().AddJsonOptions(static o => FurionJsonSerializer.ApplyPlatformOptions(o.JsonSerializerOptions)).ConfigureApplicationPartManager(manager =>
        {
            manager.FeatureProviders.Add(new FurionControllerFeatureProvider());
        });
        services.AddRazorPages();
        services.AddSingleton<FurionPageRouteModelProvider>();
        services.AddSingleton<IPageRouteModelProvider>(static provider => provider.GetRequiredService<FurionPageRouteModelProvider>());
        services.AddSingleton<IPageApplicationModelProvider, FurionPageApplicationModelProvider>();
        services.AddSingleton<FurionPluginViewLocationExpander>();
        services.AddOptions<RazorViewEngineOptions>().Configure<FurionPluginViewLocationExpander>(static (options, expander) =>
        {
            if (!options.ViewLocationExpanders.Contains(expander))
            {
                options.ViewLocationExpanders.Insert(0, expander);
            }
        });
        services.AddSingleton<UrlHelperFactory>();
        services.AddSingleton<IUrlHelperFactory>(static provider =>
            new FurionPluginScopedUrlHelperFactory(provider.GetRequiredService<UrlHelperFactory>()));
        var nativeLinkGenerator = services.LastOrDefault(static d => d.ServiceType == typeof(LinkGenerator));
        if (nativeLinkGenerator is not null)
        {
            services.RemoveAll<LinkGenerator>();
            services.AddSingleton<LinkGenerator>(provider =>
            {
                var native = nativeLinkGenerator.ImplementationInstance as LinkGenerator
                    ?? (nativeLinkGenerator.ImplementationFactory is { } factory
                        ? (LinkGenerator)factory(provider)!
                        : (LinkGenerator)ActivatorUtilities.CreateInstance(provider, nativeLinkGenerator.ImplementationType!));
                return new FurionPluginScopedLinkGenerator(native, provider.GetRequiredService<IHttpContextAccessor>());
            });
        }
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionMvcCacheAnchor>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionApiExplorerCacheAnchor>());
        services.TryAddSingleton<IFurionControllerPluginProvider, FurionLoadContextControllerPluginProvider>();
        services.TryAddSingleton<FurionControllerAuthorizationPolicyCollector>();
        services.AddSingleton(static provider => new FurionControllerConvention(provider.GetRequiredService<IOptions<FurionControllerOptions>>(), provider.GetRequiredService<IFurionControllerPluginProvider>(), provider.GetService<FurionPluginEndpointDataSource>(), provider.GetService<ILogger<FurionControllerConvention>>(), provider.GetRequiredService<FurionOptions>(), provider.GetService<IAuthorizationPolicyProvider>(), provider.GetService<FurionControllerAuthorizationPolicyCollector>()));
        services.AddSingleton<IApplicationModelProvider>(static provider => provider.GetRequiredService<FurionControllerConvention>());
        services.AddOptions<MvcOptions>().Configure<FurionControllerConvention>(static (options, convention) => options.Conventions.Add(convention));
        services.Configure<MvcOptions>(static options => options.Filters.Add<FurionPluginHtmlBoundaryFilter>());
        services.Configure<MvcOptions>(static options => options.Filters.Add<FurionExceptionFilter>());

        var nativeFileVersion = services.LastOrDefault(static d => d.ServiceType == typeof(IFileVersionProvider));
        if (nativeFileVersion is not null)
        {
            var nativeType = nativeFileVersion.ImplementationType;
            var nativeFactory = nativeFileVersion.ImplementationFactory;
            var nativeInstance = nativeFileVersion.ImplementationInstance as IFileVersionProvider;
            services.RemoveAll<IFileVersionProvider>();
            services.AddSingleton<IFileVersionProvider>(provider =>
            {
                var native = nativeInstance
                    ?? (nativeFactory is not null
                        ? (IFileVersionProvider)nativeFactory(provider)!
                        : nativeType is not null
                            ? (IFileVersionProvider)ActivatorUtilities.CreateInstance(provider, nativeType)
                            : throw new InvalidOperationException("Cannot resolve native IFileVersionProvider."));
                return new FurionPluginFileVersionProvider(native, provider.GetRequiredService<FurionPluginMountFileProvider>(), provider.GetService<FurionRootMountFileProvider>(), provider.GetRequiredService<FurionOptions>());
            });
        }
    }
}
