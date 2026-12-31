// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.Net.Http.Headers;

namespace Furion.Web.Pipeline;

/// <summary>
/// 按插件作用域改写响应里的重定向地址
/// </summary>
/// <remarks>
/// 插件根视角写的应用内地址补插件前缀，已在本插件槽内的不重复前置。
/// 外部地址与相对路径原样放行，非插件请求不处理。
/// 并按显式边界标记改写归属插件的 Cookie 路径。
/// </remarks>
internal sealed class FurionPluginScopedLocationMiddleware
{
    /// <summary>
    /// 后续请求委托
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 插件中间件前缀登记表
    /// </summary>
    private readonly FurionPluginPipelineTable? _table;

    /// <summary>
    /// 初始化插件作用域重定向地址改写中间件
    /// </summary>
    /// <param name="next">后续请求委托</param>
    /// <param name="table">插件中间件前缀登记表，默认空，为空时只处理端点归属请求</param>
    /// <exception cref="ArgumentNullException">后续请求委托为空时抛出</exception>
    public FurionPluginScopedLocationMiddleware(RequestDelegate next, FurionPluginPipelineTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
        _table = table;
    }

    /// <summary>
    /// 改写响应的位置头与 Cookie 路径
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <exception cref="ArgumentNullException">HTTP 上下文为空时抛出</exception>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var metadata = context.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
        if (metadata is null && _table is not null &&
            FurionPluginPipelineMatcher.TryResolve(context, _table, out var entry) &&
            entry.PluginId.Length > 0)
        {
            metadata = CreateMetadata(entry);
        }

        if (metadata is null || string.IsNullOrEmpty(metadata.PluginId))
        {
            return _next(context);
        }

        context.Response.OnStarting(static state =>
        {
            var (httpContext, endpointMetadata) = ((HttpContext Context, FurionPluginEndpointMetadata Metadata))state;
            RewriteLocation(httpContext, endpointMetadata);
            RewriteCookies(httpContext, endpointMetadata);
            return Task.CompletedTask;
        }, (context, metadata));

        return _next(context);
    }

    /// <summary>
    /// 按插件中间件登记项构造端点归属信息
    /// </summary>
    /// <param name="entry">插件中间件登记项</param>
    /// <returns>端点归属信息</returns>
    internal static FurionPluginEndpointMetadata CreateMetadata(FurionPluginPipelineTable.Entry entry) =>
        new(entry.PluginId, RoutePrefix: entry.RoutePrefix, PrefixBody: entry.Prefix.TrimStart('/'));

    /// <summary>
    /// 改写响应里全部位置头
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="metadata">插件端点归属信息</param>
    /// <exception cref="ArgumentNullException">上下文或归属信息为空时抛出</exception>
    internal static void RewriteLocation(HttpContext context, FurionPluginEndpointMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(metadata);
        if (!context.Response.Headers.TryGetValue(HeaderNames.Location, out var values) || values.Count == 0)
        {
            return;
        }

        string?[]? rewritten = null;
        for (var index = 0; index < values.Count; index++)
        {
            var value = values[index];
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var scoped = Scope(value, metadata, context.Request.PathBase.Value);
            if (string.Equals(scoped, value, StringComparison.Ordinal))
            {
                continue;
            }

            rewritten ??= [.. values];
            rewritten[index] = scoped;
        }

        if (rewritten is not null)
        {
            context.Response.Headers.Location = new StringValues(rewritten);
        }
    }

    /// <summary>
    /// 插件 Cookie 路径改写
    /// </summary>
    /// <remarks>
    /// 用 <see cref="FurionLinkBoundary"/> 显式声明边界的 Cookie 按标记改写。
    /// 未带标记的 Cookie 把路径收进插件作用域，根槽保持宿主根。
    /// <c>__Host-</c> 前缀的 Cookie 保持原样。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="metadata">插件端点归属信息</param>
    /// <exception cref="ArgumentNullException">上下文或归属信息为空时抛出</exception>
    internal static void RewriteCookies(HttpContext context, FurionPluginEndpointMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(metadata);
        if (!context.Response.Headers.TryGetValue(HeaderNames.SetCookie, out var values)
            || values.Count == 0)
        {
            return;
        }

        string?[]? rewritten = null;
        for (var index = 0; index < values.Count; index++)
        {
            var value = values[index];
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var scoped = TryScopeBoundaryCookie(value, context, metadata)
                ?? TryScopeCookiePath(value, metadata, context.Request.PathBase.Value);
            if (scoped is null)
            {
                continue;
            }

            if (string.Equals(scoped, value, StringComparison.Ordinal))
            {
                continue;
            }

            rewritten ??= [.. values];
            rewritten[index] = scoped;
        }

        if (rewritten is not null)
        {
            context.Response.Headers.SetCookie = new StringValues(rewritten);
        }
    }

    /// <summary>
    /// 处理显式 Cookie 边界标记
    /// </summary>
    /// <remarks>
    /// Path 带边界标记时按标记写出宿主根或目标插件路径，未带标记时原样保留。
    /// Domain 属性在显式边界下同样移除，Cookie 只保留在宿主当前域名下。
    /// </remarks>
    /// <param name="cookie">响应 Set-Cookie 值</param>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="metadata">插件端点归属信息</param>
    /// <returns>改写后的值，未带边界标记时为空</returns>
    private static string? TryScopeBoundaryCookie(string cookie, HttpContext context, FurionPluginEndpointMetadata metadata)
    {
        var segments = cookie.Split(';').ToList();
        var pathIndex = -1;
        string? marker = null;
        for (var index = 0; index < segments.Count; index++)
        {
            var equals = segments[index].IndexOf('=');
            if (equals < 0)
            {
                continue;
            }

            if (segments[index][..equals].Trim().Equals("Path", StringComparison.OrdinalIgnoreCase))
            {
                pathIndex = index;
                marker = segments[index][(equals + 1)..].Trim();
            }
        }

        if (pathIndex < 0 || marker is null
            || !FurionLinkBoundary.TryParse(marker, out var isHostRoot, out var targetPluginId, out var boundaryPath))
        {
            return null;
        }

        var pathBase = context.Request.PathBase.Value ?? string.Empty;
        segments[pathIndex] = "Path=" + (isHostRoot
            ? pathBase + boundaryPath
            : pathBase + metadata.RoutePrefix.TrimEnd('/') + "/" + targetPluginId + boundaryPath);
        for (var index = segments.Count - 1; index >= 0; index--)
        {
            var equals = segments[index].IndexOf('=');
            var name = equals < 0 ? segments[index].Trim() : segments[index][..equals].Trim();
            if (name.Equals("Domain", StringComparison.OrdinalIgnoreCase))
            {
                segments.RemoveAt(index);
            }
        }

        return string.Join(';', segments);
    }

    /// <summary>
    /// 未声明边界 Cookie 的作用域路径
    /// </summary>
    /// <remarks>
    /// 根槽插件的 Cookie 就是宿主根视角，不改写。
    /// <c>__Host-</c> 前缀要求路径为根路径，改写会让浏览器拒收。
    /// 未写路径时不改写。
    /// </remarks>
    /// <param name="cookie">响应 Set-Cookie 值</param>
    /// <param name="metadata">插件端点归属信息</param>
    /// <param name="pathBase">宿主请求基址，为空时不带基址</param>
    /// <returns>改写后的值，无需改写时为空</returns>
    private static string? TryScopeCookiePath(string cookie, FurionPluginEndpointMetadata metadata, string? pathBase)
    {
        if (metadata.Mount is FurionPluginMountSlot.Root)
        {
            return null;
        }

        var segments = cookie.Split(';').ToList();
        var nameEquals = segments[0].IndexOf('=');
        var name = (nameEquals < 0 ? segments[0] : segments[0][..nameEquals]).Trim();
        if (name.Length == 0 || name.StartsWith("__Host-", StringComparison.Ordinal))
        {
            return null;
        }

        var pathIndex = -1;
        string? path = null;
        for (var index = 0; index < segments.Count; index++)
        {
            var equals = segments[index].IndexOf('=');
            if (equals >= 0 && segments[index][..equals].Trim().Equals("Path", StringComparison.OrdinalIgnoreCase))
            {
                pathIndex = index;
                path = segments[index][(equals + 1)..].Trim();
            }
        }

        if (pathIndex < 0 || path is null || (path.Length > 0 && path[0] != '/'))
        {
            return null;
        }

        var scopeBody = metadata.ScopeRootBody();
        var relative = path;
        if (!string.IsNullOrEmpty(pathBase))
        {
            var basePrefix = pathBase.TrimEnd('/');
            if (path.Equals(basePrefix, StringComparison.OrdinalIgnoreCase))
            {
                relative = string.Empty;
            }
            else if (path.StartsWith(basePrefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                relative = path[basePrefix.Length..];
            }
        }

        var relativeBody = relative.Trim('/');
        if (relativeBody.Length > 0 && (relativeBody.Equals(scopeBody, StringComparison.OrdinalIgnoreCase)
            || relativeBody.StartsWith(scopeBody + "/", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var prefix = (pathBase ?? string.Empty) + "/" + scopeBody;
        segments[pathIndex] = "Path=" + (relativeBody.Length == 0 ? prefix : prefix + "/" + relativeBody);
        return string.Join(';', segments);
    }

    /// <summary>
    /// 把插件根视角的本地地址补上插件前缀
    /// </summary>
    /// <remarks>
    /// 以双斜杠或反斜杠开头的地址收敛为站内路径。
    /// </remarks>
    /// <param name="value">位置头的值</param>
    /// <param name="metadata">插件端点归属信息</param>
    /// <param name="pathBase">宿主请求基址，为空时不带基址</param>
    /// <returns>改写后的地址，无需改写时原样返回</returns>
    private static string? Scope(string? value, FurionPluginEndpointMetadata metadata, string? pathBase)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        if (FurionLinkBoundary.TryParse(value, out var isHostRoot, out var targetPluginId, out var boundaryPath))
        {
            if (isHostRoot)
            {
                return (pathBase ?? string.Empty) + boundaryPath;
            }

            var routePrefix = metadata.RoutePrefix.Trim('/');
            return (pathBase ?? string.Empty) +
                (routePrefix.Length == 0 ? string.Empty : "/" + routePrefix) +
                "/" + targetPluginId + boundaryPath;
        }

        var leadingSeparators = 0;
        while (leadingSeparators < value.Length
               && (value[leadingSeparators] == '/' || value[leadingSeparators] == '\\'))
        {
            leadingSeparators++;
        }

        if (leadingSeparators >= 2 || (leadingSeparators == 1 && value[0] == '\\'))
        {
            value = "/" + value[leadingSeparators..];
        }

        var virtualPath = value.StartsWith("~/", StringComparison.Ordinal);
        if (!virtualPath && value[0] != '/')
        {
            return value;
        }

        var relative = virtualPath ? value[2..] : value[1..];
        var suffixIndex = relative.IndexOfAny(['?', '#']);
        var path = suffixIndex < 0 ? relative : relative[..suffixIndex];
        var suffix = suffixIndex < 0 ? string.Empty : relative[suffixIndex..];
        if (IsInScope(path, metadata, pathBase))
        {
            return value;
        }

        return (pathBase ?? string.Empty) + metadata.ScopePath(path) + suffix;
    }

    /// <summary>
    /// 判断地址是否已经落在本插件作用域内
    /// </summary>
    /// <param name="path">去掉查询与片段的地址路径</param>
    /// <param name="metadata">插件端点归属信息</param>
    /// <param name="pathBase">宿主请求基址，为空时只按作用域根判断</param>
    /// <returns>已在作用域内时返回真</returns>
    private static bool IsInScope(string path, FurionPluginEndpointMetadata metadata, string? pathBase)
    {
        var trimmed = path.TrimStart('/');
        var rootBody = metadata.ScopeRootBody();
        if (rootBody.Length > 0 && IsSegmentPrefix(trimmed, rootBody))
        {
            return true;
        }

        var baseBody = pathBase?.Trim('/');
        return baseBody is { Length: > 0 } && IsSegmentPrefix(trimmed, baseBody);
    }

    /// <summary>
    /// 判断路径是否以指定段前缀开头
    /// </summary>
    /// <param name="path">去掉起始斜杠的路径</param>
    /// <param name="prefix">段前缀</param>
    /// <returns>按段边界命中时返回真</returns>
    private static bool IsSegmentPrefix(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
