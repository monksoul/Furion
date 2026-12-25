// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Frontend;
using HeaderNames = Microsoft.Net.Http.Headers.HeaderNames;
using System.Net.Http.Headers;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件前端静态资源挂到统一路由前缀
/// </summary>
/// <remarks>
/// 命中端点时跳过静态文件，交给端点与授权处理。
/// 未命中端点时未登录也能取用插件和管理台前端资源。
/// 构建产物与部署配置文件一律不外发，返回 404。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule)], Before = [typeof(FurionAuthenticationModule)])]
internal sealed class FurionPluginFrontendModule : IFurionModule
{
    /// <summary>
    /// 预压缩响应保留原始内容类型的上下文键
    /// </summary>
    internal const string OriginalContentTypeItemKey = "Furion.Frontend.PrecompressedContentType";

    /// <summary>
    /// 预压缩后缀在请求项里的键
    /// </summary>
    internal const string PrecompressedSuffixItemKey = "Furion.Frontend.PrecompressedSuffix";

    /// <inheritdoc />
    /// <remarks>
    /// 重复装配时释放事件不会重复订阅。
    /// </remarks>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.TryAddSingleton<FurionAdminMountFileProvider>();
        context.Services.TryAddSingleton<FurionPluginMountFileProvider>();
        context.Services.TryAddSingleton(serviceProvider => new FurionPluginHtmlBaseFileProvider(
            serviceProvider.GetRequiredService<FurionPluginMountFileProvider>(),
            serviceProvider.GetRequiredService<IFurionPluginRegistry>(),
            serviceProvider.GetRequiredService<FurionOptions>(),
            serviceProvider.GetRequiredService<IHttpContextAccessor>(),
            serviceProvider.GetRequiredService<FurionEventBus>()));
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var options = app.ApplicationServices.GetRequiredService<FurionOptions>();
        var frontendFileProvider = app.ApplicationServices.GetRequiredService<FurionPluginMountFileProvider>();
        var htmlFileProvider = app.ApplicationServices.GetRequiredService<FurionPluginHtmlBaseFileProvider>();
        var registry = app.ApplicationServices.GetRequiredService<IFurionPluginRegistry>();
        app.UseWhen(
            static httpContext => httpContext.GetEndpoint() is null,
            branch =>
            {
                branch.UseDefaultFiles(new DefaultFilesOptions
                {
                    RequestPath = options.RoutePrefix,
                    FileProvider = htmlFileProvider
                });
                branch.Use(async (httpContext, next) =>
                {
                    var requestPath = httpContext.Request.Path.Value;
                    if (requestPath is null || !requestPath.StartsWith(options.RoutePrefix + "/", StringComparison.OrdinalIgnoreCase))
                    {
                        await next(httpContext);
                        return;
                    }

                    var assetPath = requestPath[(options.RoutePrefix.Length + 1)..];
                    if (FurionFrontendAssetPolicy.IsDeniedAsset(FurionFrontendAssetPolicy.StripPrecompressedSuffix(assetPath)))
                    {
                        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }

                    if (!FurionFrontendAssetPolicy.HasStaticAssetExtension(assetPath)
                        || assetPath.EndsWith(".br", StringComparison.OrdinalIgnoreCase)
                        || assetPath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                    {
                        await next(httpContext);
                        return;
                    }

                    var suffix = ResolvePrecompressedSuffix(httpContext.Request, frontendFileProvider, assetPath);
                    if (suffix is null)
                    {
                        await next(httpContext);
                        return;
                    }

                    httpContext.Items[OriginalContentTypeItemKey] = FurionFrontendContentTypes.Resolve(assetPath);
                    httpContext.Items[PrecompressedSuffixItemKey] = suffix;
                    var originalPath = httpContext.Request.Path;
                    try
                    {
                        httpContext.Request.Path = new PathString(requestPath + suffix);
                        await next(httpContext);
                    }
                    finally
                    {
                        httpContext.Request.Path = originalPath;
                    }
                });
                branch.UseStaticFiles(new StaticFileOptions
                {
                    RequestPath = options.RoutePrefix,
                    FileProvider = htmlFileProvider,
                    ContentTypeProvider = FurionFrontendContentTypes.Provider,

                    ServeUnknownFileTypes = true,
                    DefaultContentType = "application/octet-stream",

                    OnPrepareResponse = responseContext =>
                    {
                        var response = responseContext.Context.Response;
                        response.ContentType = responseContext.Context.Items.TryGetValue(OriginalContentTypeItemKey, out var original)
                            && original is string contentType
                            ? contentType
                            : FurionFrontendContentTypes.Resolve(responseContext.File.Name);
                        if (responseContext.Context.Items.TryGetValue(PrecompressedSuffixItemKey, out var suffixItem)
                            && suffixItem is string suffix)
                        {
                            response.Headers.ContentEncoding = suffix == ".br" ? "br" : "gzip";
                            if (!ContainsAcceptEncoding(response.Headers.Vary))
                            {
                                response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
                            }
                        }

                        FurionFrontendSecurityHeaders.Apply(response);
                        if (FurionFrontendCachePolicy.ShouldApplyNoStore(responseContext.Context.Request, options.RoutePrefix, registry))
                        {
                            FurionFrontendCachePolicy.ApplyNoStore(response);
                        }
                    }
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

    /// <summary>
    /// 按编码偏好选预压缩文件后缀
    /// </summary>
    /// <remarks>
    /// 显式 q=0 视为客户端不接受，br 与 gzip 质量相等时优先 br。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="fileProvider">插件前端文件提供器</param>
    /// <param name="assetPath">去掉路由前缀的资产路径</param>
    /// <returns>选中的后缀，没有可用预压缩文件时为空</returns>
    private static string? ResolvePrecompressedSuffix(HttpRequest request, FurionPluginMountFileProvider fileProvider, string assetPath)
    {
        if (assetPath.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            || assetPath.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        double brotliQuality = -1;
        double gzipQuality = -1;
        double wildcardQuality = -1;
        foreach (var header in request.Headers.AcceptEncoding)
        {
            if (string.IsNullOrWhiteSpace(header))
            {
                continue;
            }

            foreach (var part in header.Split(','))
            {
                if (!StringWithQualityHeaderValue.TryParse(part.Trim(), out var value))
                {
                    continue;
                }

                var quality = value.Quality ?? 1d;
                switch (value.Value.Trim().ToLowerInvariant())
                {
                    case "br":
                        brotliQuality = Math.Max(brotliQuality, quality);
                        break;
                    case "gzip":
                        gzipQuality = Math.Max(gzipQuality, quality);
                        break;
                    case "*":
                        wildcardQuality = Math.Max(wildcardQuality, quality);
                        break;
                }
            }
        }

        var effectiveBrotli = brotliQuality >= 0 ? brotliQuality : wildcardQuality;
        var effectiveGzip = gzipQuality >= 0 ? gzipQuality : wildcardQuality;
        if (effectiveBrotli > 0
            && effectiveBrotli >= effectiveGzip
            && fileProvider.GetFileInfo(assetPath + ".br").Exists)
        {
            return ".br";
        }

        return effectiveGzip > 0 && fileProvider.GetFileInfo(assetPath + ".gz").Exists ? ".gz" : null;
    }
}
