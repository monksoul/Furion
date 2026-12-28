// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.AspNetCore.ResponseCompression;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端静态文件管道装配
/// </summary>
/// <remarks>
/// 只在请求未命中端点时运行。
/// </remarks>
internal static class FurionFrontendStaticPipeline
{
    /// <summary>
    /// 参与压缩的静态资源内容类型
    /// </summary>
    private static readonly string[] s_mimeTypes =
    [
        "text/html",
        "text/plain",
        "text/css",
        "text/javascript",
        "text/xml",
        "text/json",
        "application/javascript",
        "application/json",
        "application/xml",
        "application/wasm",
        "application/manifest+json",
        "image/svg+xml"
    ];

    /// <summary>
    /// 注册前端响应压缩服务
    /// </summary>
    /// <param name="services">服务集合</param>
    public static void AddServices(IServiceCollection services)
    {
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(IResponseCompressionProvider)))
        {
            return;
        }

        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = s_mimeTypes;
        });
        services.Configure<BrotliCompressionProviderOptions>(static options => options.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(static options => options.Level = CompressionLevel.Fastest);
    }

    /// <summary>
    /// 在端点未命中的请求上装配前端静态管道
    /// </summary>
    /// <param name="app">应用构建器</param>
    /// <param name="configure">静态分支配置</param>
    public static void UseWhenEndpointMissing(IApplicationBuilder app, Action<IApplicationBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(configure);
        app.UseWhen(static context => context.GetEndpoint() is null, configure);
    }

    /// <summary>
    /// 启用响应压缩与默认文件
    /// </summary>
    /// <param name="branch">静态分支</param>
    /// <param name="fileProvider">前端文件提供器</param>
    /// <param name="requestPath">请求路径前缀，空表示根路径</param>
    public static void UseDefaults(IApplicationBuilder branch, IFileProvider fileProvider, string? requestPath)
    {
        branch.UseResponseCompression();
        var options = new DefaultFilesOptions { FileProvider = fileProvider };
        if (!string.IsNullOrEmpty(requestPath))
        {
            options.RequestPath = requestPath;
        }

        branch.UseDefaultFiles(options);
    }

    /// <summary>
    /// 启用静态文件
    /// </summary>
    /// <param name="branch">静态分支</param>
    /// <param name="fileProvider">前端文件提供器</param>
    /// <param name="requestPath">请求路径前缀，空表示根路径</param>
    /// <param name="onPrepareResponse">响应写出前回调</param>
    public static void UseStaticFiles(IApplicationBuilder branch, IFileProvider fileProvider, string? requestPath,
        Action<StaticFileResponseContext> onPrepareResponse)
    {
        var options = new StaticFileOptions
        {
            FileProvider = fileProvider,
            ContentTypeProvider = FurionFrontendContentTypes.Provider,
            ServeUnknownFileTypes = true,
            DefaultContentType = FurionFrontendContentTypes.DefaultContentType,
            OnPrepareResponse = onPrepareResponse
        };
        if (!string.IsNullOrEmpty(requestPath))
        {
            options.RequestPath = requestPath;
        }

        branch.UseStaticFiles(options);
    }

    /// <summary>
    /// 写入安全头与缓存头
    /// </summary>
    /// <param name="responseContext">静态文件响应上下文</param>
    /// <param name="record">归属插件记录，空表示无归属</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="precompressedSuffix">预压缩后缀，空表示未命中预压缩副本</param>
    public static void ApplyResponseHeaders(StaticFileResponseContext responseContext, FurionPluginRecord? record,
        string routePrefix, string? precompressedSuffix)
    {
        var context = responseContext.Context;
        FurionFrontendSecurityHeaders.Apply(context.Response);
        FurionFrontendCachePolicy.ApplyStatic(context.Request, context.Response, record, routePrefix, precompressedSuffix);
    }
}
