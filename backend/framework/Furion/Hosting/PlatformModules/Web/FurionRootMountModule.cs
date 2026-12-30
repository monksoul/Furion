// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Routing;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把根前端插件的静态资源挂到宿主根地址
/// </summary>
/// <remarks>
/// 未命中的请求交回宿主管道，有活跃根前端时深链回退返回入口页。
/// 静态 HTML 与深链回退都注入宿主根基地址。
/// 根前端卸载后深链回退失效，未命中的页面请求回到宿主原生的 404。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionRootMountModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.TryAddSingleton(sp => new FurionRootMountFileProvider(
            sp.GetRequiredService<IFurionPluginRegistry>(),
            sp.GetRequiredService<FurionEventBus>(),
            sp.GetServices<EndpointDataSource>(),
            sp.GetRequiredService<FurionOptions>()));
        context.Services.TryAddSingleton(sp => new FurionRootMountFallback(
            sp.GetRequiredService<FurionRootMountFileProvider>(),
            sp.GetRequiredService<FurionOptions>(),
            sp.GetRequiredService<FurionFrontendScriptCatalog>()));
        FurionFrontendStaticPipeline.AddServices(context.Services);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 根槽静态托管与文件提供器都拒绝构建残留与部署配置，命中时返回 404。
    /// </remarks>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var options = app.ApplicationServices.GetRequiredService<FurionOptions>();
        var routePrefix = options.RoutePrefix;
        var rootProvider = app.ApplicationServices.GetRequiredService<FurionRootMountFileProvider>();
        var fallback = app.ApplicationServices.GetRequiredService<FurionRootMountFallback>();
        var registry = app.ApplicationServices.GetRequiredService<IFurionPluginRegistry>();
        var scripts = app.ApplicationServices.GetRequiredService<FurionFrontendScriptCatalog>();
        var htmlProvider = new FurionPluginHtmlBaseFileProvider(
            rootProvider,
            registry,
            options,
            app.ApplicationServices.GetRequiredService<IHttpContextAccessor>(),
            app.ApplicationServices.GetRequiredService<FurionEventBus>(),
            slot: FurionPluginMountSlot.Root,
            scriptCatalog: scripts);
        var fileProvider = new FurionFrontendAssetRewriteFileProvider(
            htmlProvider,
            registry,
            options,
            app.ApplicationServices.GetRequiredService<IHttpContextAccessor>(),
            app.ApplicationServices.GetRequiredService<FurionEventBus>(),
            slot: FurionPluginMountSlot.Root,
            scriptCatalog: scripts);
        fallback.Subscribe(app.ApplicationServices.GetRequiredService<FurionEventBus>());
        fallback.Synchronize();

        FurionFrontendStaticPipeline.UseWhenEndpointMissing(app, branch =>
        {
            FurionFrontendStaticPipeline.UseDefaults(branch, fileProvider, null);
            branch.Use(async (httpContext, next) =>
            {
                if (FurionFrontendAssetPolicy.IsDeniedAssetPath(httpContext.Request.Path.Value ?? string.Empty))
                {
                    httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next(httpContext);
            });
            FurionFrontendStaticPipeline.UseStaticFiles(branch, fileProvider, null, responseContext =>
                FurionFrontendStaticPipeline.ApplyResponseHeaders(responseContext,
                    registry.FindActiveRootMount(), routePrefix, null));
            branch.Use(fallback.InvokeAsync);
        });
    }
}
