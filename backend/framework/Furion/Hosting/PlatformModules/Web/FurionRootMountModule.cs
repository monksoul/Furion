// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Routing;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把根前端插件的静态资源挂到宿主根地址
/// </summary>
/// <remarks>
/// 未命中的请求交回宿主管道。
/// 有活跃根前端时启用深链回退，Accept 含 text/html 的请求返回入口页。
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
            sp.GetRequiredService<FurionOptions>()));
    }

    /// <inheritdoc />
    /// <remarks>
    /// 根槽静态托管与文件提供器都拒绝构建残留与部署配置，命中时返回 404。
    /// </remarks>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var rootProvider = app.ApplicationServices.GetRequiredService<FurionRootMountFileProvider>();
        var fallback = app.ApplicationServices.GetRequiredService<FurionRootMountFallback>();
        var registry = app.ApplicationServices.GetRequiredService<IFurionPluginRegistry>();
        fallback.Subscribe(app.ApplicationServices.GetRequiredService<FurionEventBus>());
        fallback.Synchronize();

        app.UseWhen(
            static httpContext => httpContext.GetEndpoint() is null,
            branch =>
            {
                branch.UseDefaultFiles(new DefaultFilesOptions { FileProvider = rootProvider });
                branch.Use(async (httpContext, next) =>
                {
                    if (FurionFrontendAssetPolicy.IsDeniedAssetPath(httpContext.Request.Path.Value ?? string.Empty))
                    {
                        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }

                    await next(httpContext);
                });
                branch.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = rootProvider,
                    ContentTypeProvider = FurionFrontendContentTypes.Provider,
                    ServeUnknownFileTypes = true,
                    DefaultContentType = "application/octet-stream",
                    OnPrepareResponse = responseContext =>
                    {
                        FurionFrontendSecurityHeaders.Apply(responseContext.Context.Response);
                        if (FurionFrontendCachePolicy.ShouldApplyNoStore(registry.FindActiveRootMount()))
                        {
                            FurionFrontendCachePolicy.ApplyNoStore(responseContext.Context.Response);
                        }
                    }
                });
                branch.Use(fallback.InvokeAsync);
            });
    }
}
