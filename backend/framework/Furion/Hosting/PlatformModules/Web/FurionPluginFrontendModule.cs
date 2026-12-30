// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Frontend;
using Furion.Web.Pipeline;
using HeaderNames = Microsoft.Net.Http.Headers.HeaderNames;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件前端静态资源挂到统一路由前缀
/// </summary>
/// <remarks>
/// 命中端点时跳过静态文件，交给端点与授权处理。
/// 未命中端点时未登录也能取用插件和管理台前端资源。
/// 构建产物与部署配置文件一律不外发，返回 404。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionRootMountModule)], Before = [typeof(FurionAuthenticationModule)])]
internal sealed class FurionPluginFrontendModule : IFurionModule
{
    /// <inheritdoc />
    /// <remarks>
    /// 重复装配时释放事件不会重复订阅。
    /// </remarks>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.TryAddSingleton<FurionAdminMountFileProvider>();
        context.Services.TryAddSingleton<FurionPluginMountFileProvider>();
        FurionFrontendStaticPipeline.AddServices(context.Services);
        context.Services.TryAddSingleton(serviceProvider => new FurionPluginHtmlBaseFileProvider(
            serviceProvider.GetRequiredService<FurionPluginMountFileProvider>(),
            serviceProvider.GetRequiredService<IFurionPluginRegistry>(),
            serviceProvider.GetRequiredService<FurionOptions>(),
            serviceProvider.GetRequiredService<IHttpContextAccessor>(),
            serviceProvider.GetRequiredService<FurionEventBus>(),
            scriptCatalog: serviceProvider.GetRequiredService<FurionFrontendScriptCatalog>()));
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var options = app.ApplicationServices.GetRequiredService<FurionOptions>();
        var routePrefix = options.RoutePrefix;
        var htmlFileProvider = app.ApplicationServices.GetRequiredService<FurionPluginHtmlBaseFileProvider>();
        var registry = app.ApplicationServices.GetRequiredService<IFurionPluginRegistry>();
        var fileProvider = new FurionFrontendAssetRewriteFileProvider(
            htmlFileProvider,
            registry,
            options,
            app.ApplicationServices.GetRequiredService<IHttpContextAccessor>(),
            app.ApplicationServices.GetRequiredService<FurionEventBus>(),
            scriptCatalog: app.ApplicationServices.GetRequiredService<FurionFrontendScriptCatalog>());
        FurionFrontendStaticPipeline.UseWhenEndpointMissing(app, branch =>
        {
            FurionFrontendStaticPipeline.UseDefaults(branch, fileProvider, routePrefix);
            branch.UseMiddleware<FurionPluginFrontendRequestMiddleware>();
            FurionFrontendStaticPipeline.UseStaticFiles(branch, fileProvider, routePrefix, responseContext =>
            {
                var context = responseContext.Context;
                var response = context.Response;
                response.ContentType = context.Items.TryGetValue(FurionPluginFrontendRequestMiddleware.OriginalContentTypeItemKey, out var original)
                    && original is string contentType
                    ? contentType
                    : FurionFrontendContentTypes.Resolve(responseContext.File.Name);
                string? suffix = null;
                if (context.Items.TryGetValue(FurionPluginFrontendRequestMiddleware.PrecompressedSuffixItemKey, out var suffixItem)
                    && suffixItem is string selectedSuffix)
                {
                    suffix = selectedSuffix;
                    response.Headers.ContentEncoding = selectedSuffix == ".br" ? "br" : "gzip";
                    if (!ContainsAcceptEncoding(response.Headers.Vary))
                    {
                        response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
                    }
                }

                FurionFrontendStaticPipeline.ApplyResponseHeaders(responseContext,
                    FurionFrontendCachePolicy.ResolveRecord(context.Request, routePrefix, registry), routePrefix, suffix);
            });
        });
    }

    /// <summary>
    /// 判断 Vary 头是否已声明接受编码
    /// </summary>
    /// <param name="vary">Vary 响应头的全部值</param>
    /// <returns>已包含时返回真</returns>
    private static bool ContainsAcceptEncoding(StringValues vary)
    {
        foreach (var value in vary)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (string.Equals(token, HeaderNames.AcceptEncoding, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
