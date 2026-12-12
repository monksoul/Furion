// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Web;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 按插件作用域改写出站 URL 的帮助器
/// </summary>
/// <remarks>
/// 只改写 <c>Content</c>、<c>Action</c>、<c>RouteUrl</c>、<c>Link</c> 四个成员的地址。
/// 命名路由只写短名，地址优先指向当前插件端点，取不到时回退宿主同名路由。
/// 宿主请求没有插件归属时行为不变。
/// </remarks>
internal sealed class FurionPluginScopedUrlRewriter : IUrlHelper
{
    /// <summary>
    /// 原生 URL 帮助器
    /// </summary>
    private readonly IUrlHelper _inner;

    /// <summary>
    /// 当前动作上下文
    /// </summary>
    private readonly ActionContext _context;

    /// <summary>
    /// 初始化插件作用域 URL 帮助器
    /// </summary>
    /// <param name="inner">原生 URL 帮助器</param>
    /// <param name="context">当前动作上下文</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionPluginScopedUrlRewriter(IUrlHelper inner, ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(context);
        _inner = inner;
        _context = context;
    }

    /// <inheritdoc />
    public ActionContext ActionContext => _context;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">动作上下文为空时抛出</exception>
    public string? Action(UrlActionContext actionContext)
    {
        ArgumentNullException.ThrowIfNull(actionContext);
        if (CurrentPluginId() is { Length: > 0 } pluginId)
        {
            var values = new RouteValueDictionary(actionContext.Values);
            if (values.TryAdd(FurionDefaults.PluginRouteValueName, pluginId))
            {
                actionContext.Values = values;
            }
        }

        return _inner.Action(actionContext);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">路由上下文为空时抛出</exception>
    public string? RouteUrl(UrlRouteContext routeContext)
    {
        ArgumentNullException.ThrowIfNull(routeContext);
        if (ResolveBoundaryTarget(routeContext.RouteName) is { } boundaryRoute)
        {
            return boundaryRoute;
        }

        var pluginId = CurrentPluginId();
        if (routeContext.RouteName is { Length: > 0 } routeName && pluginId is { Length: > 0 })
        {
            routeContext.RouteName = FurionPluginCodeQualifier.Qualify(pluginId, routeName);
            var scopedUrl = _inner.RouteUrl(routeContext);
            if (scopedUrl is not null)
            {
                return scopedUrl;
            }

            routeContext.RouteName = routeName;
            return _inner.RouteUrl(routeContext);
        }

        if (routeContext.RouteName is null && pluginId is { Length: > 0 })
        {
            var values = new RouteValueDictionary(routeContext.Values);
            if (values.TryAdd(FurionDefaults.PluginRouteValueName, pluginId))
            {
                routeContext.Values = values;
            }
        }

        return _inner.RouteUrl(routeContext);
    }

    /// <inheritdoc />
    /// <remarks>
    /// ~/ 开头的路径映射到插件前端静态资源根。
    /// 插件槽的地址再拼前端声明的 <c>basePath</c>。
    /// </remarks>
    public string? Content(string? contentPath)
    {
        if (ResolveBoundaryTarget(contentPath) is { } boundaryContent)
        {
            return boundaryContent;
        }

        if (!string.IsNullOrEmpty(contentPath) && contentPath.StartsWith("~/", StringComparison.Ordinal))
        {
            if (CurrentMetadata() is { PluginId.Length: > 0 } metadata)
            {
                var suffixIndex = contentPath.IndexOfAny(['?', '#']);
                var pathPart = suffixIndex < 0 ? contentPath[2..] : contentPath[2..suffixIndex];
                var suffix = suffixIndex < 0 ? string.Empty : contentPath[suffixIndex..];
                var resolved = _inner.Content("~" + metadata.ScopeAssetPath(pathPart, ResolveFrontendBasePath(metadata)));
                return resolved is null ? null : resolved + suffix;
            }
        }

        return _inner.Content(contentPath);
    }

    /// <inheritdoc />
    public string? Link(string? routeName, object? values)
    {
        if (ResolveBoundaryTarget(routeName) is { } boundaryLink)
        {
            return boundaryLink;
        }

        var pluginId = CurrentPluginId();
        if (routeName is { Length: > 0 } && pluginId is { Length: > 0 })
        {
            var scopedLink = _inner.Link(FurionPluginCodeQualifier.Qualify(pluginId, routeName), values);
            return scopedLink ?? _inner.Link(routeName, values);
        }

        if (routeName is null && pluginId is { Length: > 0 })
        {
            var routeValues = new RouteValueDictionary(values);
            if (routeValues.TryAdd(FurionDefaults.PluginRouteValueName, pluginId))
            {
                return _inner.Link(routeName, routeValues);
            }
        }

        return _inner.Link(routeName, values);
    }

    /// <inheritdoc />
    public bool IsLocalUrl(string? url) => _inner.IsLocalUrl(url);

    /// <summary>
    /// 解析出站边界标记为宿主根或目标插件地址
    /// </summary>
    /// <remarks>
    /// 标记由 <see cref="FurionLinkBoundary" /> 构造，解析结果即最终公开路径。
    /// 标记不加当前插件前缀。
    /// </remarks>
    /// <param name="value">候选值，可能是标记或普通地址</param>
    /// <returns>最终公开路径，不是标记时为空</returns>
    private string? ResolveBoundaryTarget(string? value)
    {
        if (string.IsNullOrEmpty(value)
            || !FurionLinkBoundary.TryParse(value, out var isHostRoot, out var targetPluginId, out var boundaryPath))
        {
            return null;
        }

        var metadata = CurrentMetadata();
        var pathBase = _context.HttpContext?.Request.PathBase.Value ?? string.Empty;
        if (isHostRoot)
        {
            return pathBase + boundaryPath;
        }

        var routePrefix = (metadata?.RoutePrefix ?? FurionDefaults.RoutePrefix).TrimEnd('/');
        return pathBase + routePrefix + "/" + targetPluginId + boundaryPath;
    }

    /// <summary>
    /// 读取当前请求端点携带的插件标识
    /// </summary>
    /// <returns>插件标识，非插件请求为空</returns>
    private string? CurrentPluginId() =>
        _context.HttpContext?.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;

    /// <summary>
    /// 读取当前请求端点携带的插件端点元数据
    /// </summary>
    /// <returns>插件端点元数据，非插件请求为空</returns>
    private FurionPluginEndpointMetadata? CurrentMetadata() =>
        _context.HttpContext?.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>();

    /// <summary>
    /// 读取端点归属插件自己的前端资源子路径
    /// </summary>
    /// <param name="metadata">插件端点元数据</param>
    /// <returns>前端资源子路径，未登记时为空</returns>
    private string? ResolveFrontendBasePath(FurionPluginEndpointMetadata metadata)
    {
        var services = _context.HttpContext?.RequestServices;
        if (services is FurionRequestServiceProvider requestServices
            && requestServices.ResolvePluginService(metadata.PluginId, typeof(IFurionPluginIdentity)) is IFurionPluginIdentity requestIdentity)
        {
            return requestIdentity.BasePath;
        }

        if (services?.GetService(typeof(IFurionPluginIdentity)) is IFurionPluginIdentity currentIdentity)
        {
            return currentIdentity.BasePath;
        }

        if (services?.GetService(typeof(IFurionPluginIdentityProvider)) is IFurionPluginIdentityProvider identities)
        {
            return identities.Get(metadata.PluginId).BasePath;
        }

        return null;
    }
}
