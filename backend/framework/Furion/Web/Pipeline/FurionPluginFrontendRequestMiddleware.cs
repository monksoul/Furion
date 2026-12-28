// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Frontend;
using System.Net.Http.Headers;

namespace Furion.Web.Pipeline;

/// <summary>
/// 处理插件前端静态请求的路径改写与预压缩协商
/// </summary>
/// <remarks>
/// 有可用预压缩副本时，统一前缀内的静态资源按编码偏好改写请求路径。
/// 不匹配的请求原样交给后续管道。
/// </remarks>
internal sealed class FurionPluginFrontendRequestMiddleware
{
    /// <summary>
    /// 预压缩响应保留原始内容类型的上下文键
    /// </summary>
    internal const string OriginalContentTypeItemKey = "Furion.Frontend.PrecompressedContentType";

    /// <summary>
    /// 预压缩后缀在请求项里的键
    /// </summary>
    internal const string PrecompressedSuffixItemKey = "Furion.Frontend.PrecompressedSuffix";

    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 插件前端文件提供器
    /// </summary>
    private readonly FurionPluginMountFileProvider _fileProvider;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 带尾斜杠的统一路由前缀
    /// </summary>
    private readonly string _routePrefixWithSlash;

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 初始化插件前端请求中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="fileProvider">插件前端文件提供器</param>
    /// <param name="options">大脑配置</param>
    /// <param name="registry">插件注册中心</param>
    /// <exception cref="ArgumentNullException">任一依赖为空时抛出</exception>
    public FurionPluginFrontendRequestMiddleware(RequestDelegate next, FurionPluginMountFileProvider fileProvider,
        FurionOptions options, IFurionPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(fileProvider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(registry);
        _next = next;
        _fileProvider = fileProvider;
        _routePrefix = options.RoutePrefix;
        _routePrefixWithSlash = _routePrefix + "/";
        _registry = registry;
    }

    /// <summary>
    /// 处理插件前端静态请求
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var originalPath = context.Request.Path;
        var requestPath = originalPath.Value;
        if (string.IsNullOrEmpty(requestPath)
            || !requestPath.StartsWith(_routePrefixWithSlash, StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var assetPath = requestPath[(_routePrefix.Length + 1)..];
        if (FurionFrontendAssetPolicy.IsDeniedAssetPath(assetPath))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (FurionFrontendAssetPolicy.HasStaticAssetExtension(assetPath)
            && ResolvePrecompressedSuffix(context.Request, assetPath) is { } suffix)
        {
            context.Items[OriginalContentTypeItemKey] = FurionFrontendContentTypes.Resolve(assetPath);
            context.Items[PrecompressedSuffixItemKey] = suffix;
            requestPath += suffix;
        }

        if (string.Equals(requestPath, originalPath.Value, StringComparison.Ordinal))
        {
            await _next(context);
            return;
        }

        try
        {
            context.Request.Path = new PathString(requestPath);
            await _next(context);
        }
        finally
        {
            context.Request.Path = originalPath;
        }
    }

    /// <summary>
    /// 按编码偏好选预压缩文件后缀
    /// </summary>
    /// <remarks>
    /// 显式 q=0 视为客户端不接受，br 与 gzip 质量相等时优先 br。
    /// 声明根路径改写的插件前端 CSS 不选预压缩副本。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="assetPath">去掉路由前缀的资产路径</param>
    /// <returns>选中的后缀，没有可用预压缩文件时为空</returns>
    private string? ResolvePrecompressedSuffix(HttpRequest request, string assetPath)
    {
        if (FurionFrontendAssetPolicy.IsHtmlPath(assetPath))
        {
            return null;
        }

        if (FurionFrontendAssetPolicy.IsCssPath(assetPath)
            && FurionFrontendCachePolicy.ResolveRecord(request, _routePrefix, _registry)?.Manifest.Frontend?.RewritePaths is { Count: > 0 })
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
                var encoding = value.Value.AsSpan().Trim();
                if (encoding.Equals("br", StringComparison.OrdinalIgnoreCase))
                {
                    brotliQuality = Math.Max(brotliQuality, quality);
                }
                else if (encoding.Equals("gzip", StringComparison.OrdinalIgnoreCase))
                {
                    gzipQuality = Math.Max(gzipQuality, quality);
                }
                else if (encoding.Equals("*", StringComparison.Ordinal))
                {
                    wildcardQuality = Math.Max(wildcardQuality, quality);
                }
            }
        }

        var effectiveBrotli = brotliQuality >= 0 ? brotliQuality : wildcardQuality;
        var effectiveGzip = gzipQuality >= 0 ? gzipQuality : wildcardQuality;
        if (effectiveBrotli > 0
            && effectiveBrotli >= effectiveGzip
            && _fileProvider.GetFileInfo(assetPath + ".br").Exists)
        {
            return ".br";
        }

        return effectiveGzip > 0 && _fileProvider.GetFileInfo(assetPath + ".gz").Exists ? ".gz" : null;
    }
}
