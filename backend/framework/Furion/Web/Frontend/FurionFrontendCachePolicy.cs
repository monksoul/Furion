// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Endpoints;
using Microsoft.Net.Http.Headers;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端静态资源的缓存策略
/// </summary>
/// <remarks>
/// 按清单 <c>frontend.cachePolicy</c> 与 <c>frontend.immutablePaths</c> 写响应头。
/// <c>no-store</c> 优先级最高，其次 HTML 不缓存页面，最后按声明写长期缓存。
/// </remarks>
internal static class FurionFrontendCachePolicy
{
    /// <summary>
    /// 禁止缓存时写入的响应头值
    /// </summary>
    private const string NoStoreCacheControl = "no-store, no-cache, must-revalidate, max-age=0";

    /// <summary>
    /// HTML 响应写入的缓存头值
    /// </summary>
    private const string NoCacheCacheControl = "no-cache";

    /// <summary>
    /// 长期缓存响应写入的缓存头值
    /// </summary>
    private const string ImmutableCacheControl = "public, max-age=31536000, immutable";

    /// <summary>
    /// 解析统一路由前缀下请求归属的插件记录
    /// </summary>
    /// <remarks>
    /// 前缀内的请求按首段插件标识找普通插件前端，找不到时归管理控制台。
    /// 前缀外的请求返回空。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="registry">插件注册中心</param>
    /// <returns>归属插件记录，无法归属时为空</returns>
    /// <exception cref="ArgumentNullException">请求、注册中心或统一路由前缀为空时抛出</exception>
    /// <exception cref="ArgumentException">统一路由前缀为空或只含空白时抛出</exception>
    public static FurionPluginRecord? ResolveRecord(HttpRequest request, string routePrefix, IFurionPluginRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentException.ThrowIfNullOrWhiteSpace(routePrefix);

        var path = request.Path.Value;
        if (string.IsNullOrEmpty(path))
        {
            return registry.FindActiveAdminMount();
        }

        var prefix = routePrefix.AsSpan().TrimEnd('/');
        var pathSpan = path.AsSpan();
        if (!pathSpan.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || pathSpan.Length <= prefix.Length
            || pathSpan[prefix.Length] != '/')
        {
            return null;
        }

        var relative = pathSpan[(prefix.Length + 1)..].Trim('/');
        if (relative.IsEmpty)
        {
            return registry.FindActiveAdminMount();
        }

        var slash = relative.IndexOf('/');
        var firstSegment = (slash < 0 ? relative : relative[..slash]).ToString();
        var record = registry.FindActive(firstSegment);
        return record?.Manifest.MountAt is FurionPluginMountSlot.Plugin
            ? record
            : registry.FindActiveAdminMount();
    }

    /// <summary>
    /// 判断插件记录是否声明禁止缓存
    /// </summary>
    /// <param name="record">插件记录，空表示无归属</param>
    /// <returns>声明禁止缓存时为真</returns>
    public static bool ShouldApplyNoStore(FurionPluginRecord? record)
        => record?.Manifest.Frontend is { CachePolicy: { Length: > 0 } policy }
           && string.Equals(policy, FurionPluginFrontend.NoStoreCachePolicy, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 写入禁止缓存响应头
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <exception cref="ArgumentNullException">响应为空时抛出</exception>
    public static void ApplyNoStore(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers[HeaderNames.CacheControl] = NoStoreCacheControl;
        response.Headers[HeaderNames.Pragma] = "no-cache";
        response.Headers[HeaderNames.Expires] = "0";
    }

    /// <summary>
    /// 写入静态文件响应的缓存头
    /// </summary>
    /// <remarks>
    /// 声明 <c>no-store</c> 时全部资源都不缓存。
    /// HTML 响应写 <c>no-cache</c>，包含入口页与前端路由回退入口页。
    /// 命中 <c>immutablePaths</c> 的资源写一年强缓存。
    /// </remarks>
    /// <param name="request">HTTP 请求</param>
    /// <param name="response">HTTP 响应</param>
    /// <param name="record">归属插件记录，空表示无归属</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="precompressedSuffix">预压缩后缀，空表示未命中预压缩副本</param>
    /// <exception cref="ArgumentNullException">请求或响应为空时抛出</exception>
    public static void ApplyStatic(HttpRequest request, HttpResponse response, FurionPluginRecord? record, string routePrefix, string? precompressedSuffix)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);
        if (ShouldApplyNoStore(record))
        {
            ApplyNoStore(response);
            return;
        }

        if (record is null)
        {
            return;
        }

        if (IsHtmlResponse(response))
        {
            response.Headers[HeaderNames.CacheControl] = NoCacheCacheControl;
            return;
        }

        if (record.Manifest.Frontend is not { } frontend)
        {
            return;
        }

        var assetPath = ResolveAssetPath(request.Path.Value, record.Manifest, routePrefix, precompressedSuffix);
        if (!assetPath.IsEmpty && IsImmutableAsset(frontend.ImmutablePaths, assetPath))
        {
            response.Headers[HeaderNames.CacheControl] = ImmutableCacheControl;
        }
    }

    /// <summary>
    /// 写入根槽深链回退入口页的缓存头
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <param name="record">活跃根前端插件记录，空表示无归属</param>
    /// <exception cref="ArgumentNullException">响应为空时抛出</exception>
    public static void ApplyFallbackHtml(HttpResponse response, FurionPluginRecord? record)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (ShouldApplyNoStore(record))
        {
            ApplyNoStore(response);
            return;
        }

        response.Headers[HeaderNames.CacheControl] = NoCacheCacheControl;
    }

    /// <summary>
    /// 判断响应是否为 HTML
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <returns>内容类型为 text/html 时为真</returns>
    private static bool IsHtmlResponse(HttpResponse response)
        => response.ContentType is { } contentType
           && contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 取请求相对前端资源目录的路径
    /// </summary>
    /// <param name="requestPath">请求路径</param>
    /// <param name="manifest">插件清单</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="precompressedSuffix">预压缩后缀，空表示未命中预压缩副本</param>
    /// <returns>相对资源路径，无法归属时为空</returns>
    private static ReadOnlySpan<char> ResolveAssetPath(string? requestPath, FurionPluginManifest manifest, string routePrefix, string? precompressedSuffix)
    {
        var path = requestPath.AsSpan();
        if (path.IsEmpty)
        {
            return default;
        }

        var prefixBody = manifest.GetFrontendPrefixBody(routePrefix);
        if (prefixBody.Length == 0)
        {
            path = path.TrimStart('/');
        }
        else
        {
            var prefix = prefixBody.AsSpan().Trim('/');
            if (path.Length <= prefix.Length + 1
                || path[0] != '/'
                || path[prefix.Length + 1] != '/'
                || !path.Slice(1, prefix.Length).Equals(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return default;
            }

            path = path[(prefix.Length + 2)..];
        }

        var suffix = precompressedSuffix.AsSpan();
        if (!suffix.IsEmpty && path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^suffix.Length];
        }

        return path;
    }

    /// <summary>
    /// 判断资源是否命中长期缓存声明
    /// </summary>
    /// <param name="immutablePaths">长期缓存路径声明</param>
    /// <param name="assetPath">相对资源路径</param>
    /// <returns>命中时为真</returns>
    private static bool IsImmutableAsset(IReadOnlyList<string>? immutablePaths, ReadOnlySpan<char> assetPath)
    {
        if (immutablePaths is not { Count: > 0 })
        {
            return false;
        }

        foreach (var immutablePath in immutablePaths)
        {
            if (string.IsNullOrEmpty(immutablePath))
            {
                continue;
            }

            var entry = immutablePath.AsSpan();
            if (entry[^1] == '/')
            {
                if (assetPath.StartsWith(entry, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            else if (assetPath.Equals(entry, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
