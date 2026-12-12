// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Routing;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 按插件作用域生成链接的生成器
/// </summary>
/// <remarks>
/// 插件控制器生成的动作与路由 URL 自动带运行时前缀，多插件同名端点不串扰。
/// 命名路由自动带插件标识前缀，插件里只写短名。
/// 宿主请求没有插件归属时按原生行为生成。
/// </remarks>
internal sealed class FurionPluginScopedLinkGenerator : LinkGenerator
{
    /// <summary>
    /// 原生链接生成器
    /// </summary>
    private readonly LinkGenerator _inner;

    /// <summary>
    /// 当前请求访问器
    /// </summary>
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 初始化插件作用域链接生成器
    /// </summary>
    /// <param name="inner">原生链接生成器</param>
    /// <param name="httpContextAccessor">当前请求访问器</param>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public FurionPluginScopedLinkGenerator(LinkGenerator inner, IHttpContextAccessor httpContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(httpContextAccessor);
        _inner = inner;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public override string? GetPathByAddress<TAddress>(HttpContext httpContext, TAddress address, RouteValueDictionary? values, RouteValueDictionary? ambientValues = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null)
    {
        values ??= new RouteValueDictionary();
        if (TryQualifyNamedAddress(address, ambientValues, out var qualified))
        {
            return _inner.GetPathByAddress(httpContext, qualified, values, ambientValues, pathBase, fragment, options)
                ?? _inner.GetPathByAddress(httpContext, address, values, ambientValues, pathBase, fragment, options);
        }

        InjectPluginId(ref values, address);
        return _inner.GetPathByAddress(httpContext, address, values, ambientValues, pathBase, fragment, options);
    }

    /// <inheritdoc />
    public override string? GetUriByAddress<TAddress>(HttpContext httpContext, TAddress address, RouteValueDictionary? values, RouteValueDictionary? ambientValues = null, string? scheme = null, HostString? host = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null)
    {
        values ??= new RouteValueDictionary();
        if (TryQualifyNamedAddress(address, ambientValues, out var qualified))
        {
            return _inner.GetUriByAddress(httpContext, qualified, values, ambientValues, scheme, host, pathBase, fragment, options)
                ?? _inner.GetUriByAddress(httpContext, address, values, ambientValues, scheme, host, pathBase, fragment, options);
        }

        InjectPluginId(ref values, address);
        return _inner.GetUriByAddress(httpContext, address, values, ambientValues, scheme, host, pathBase, fragment, options);
    }

    /// <inheritdoc />
    public override string? GetPathByAddress<TAddress>(TAddress address, RouteValueDictionary? values, PathString pathBase = default, FragmentString fragment = default, LinkOptions? options = null)
    {
        values ??= new RouteValueDictionary();
        if (TryQualifyNamedAddress(address, null, out var qualified))
        {
            return _inner.GetPathByAddress(qualified, values, pathBase, fragment, options)
                ?? _inner.GetPathByAddress(address, values, pathBase, fragment, options);
        }

        InjectPluginId(ref values, address);
        return _inner.GetPathByAddress(address, values, pathBase, fragment, options);
    }

    /// <inheritdoc />
    public override string? GetUriByAddress<TAddress>(TAddress address, RouteValueDictionary? values, string scheme, HostString host = default, PathString pathBase = default, FragmentString fragment = default, LinkOptions? options = null)
    {
        values ??= new RouteValueDictionary();
        if (TryQualifyNamedAddress(address, null, out var qualified))
        {
            return _inner.GetUriByAddress(qualified, values, scheme, host, pathBase, fragment, options)
                ?? _inner.GetUriByAddress(address, values, scheme, host, pathBase, fragment, options);
        }

        InjectPluginId(ref values, address);
        return _inner.GetUriByAddress(address, values, scheme, host, pathBase, fragment, options);
    }

    /// <summary>
    /// 命名路由按当前插件改写成插件内唯一的名字
    /// </summary>
    /// <remarks>
    /// 只有插件请求里的命名路由才改写，宿主请求保持原样。
    /// 改写后的名字解析不到时回退短名。
    /// </remarks>
    /// <param name="address">链接地址</param>
    /// <param name="ambientValues">环境路由值，空时沿用地址自带的环境值</param>
    /// <param name="qualified">改写后的地址，不需要改写时为空</param>
    /// <returns>需要改写返回真</returns>
    private bool TryQualifyNamedAddress(object? address, RouteValueDictionary? ambientValues, out RouteValuesAddress qualified)
    {
        qualified = null!;
        if (address is not RouteValuesAddress { RouteName: { Length: > 0 } routeName } named)
        {
            return false;
        }

        if (CurrentPluginId() is not { Length: > 0 } pluginId)
        {
            return false;
        }

        qualified = new RouteValuesAddress
        {
            RouteName = FurionPluginCodeQualifier.Qualify(pluginId, routeName),
            ExplicitValues = named.ExplicitValues,
            AmbientValues = ambientValues ?? named.AmbientValues
        };
        return true;
    }

    /// <summary>
    /// 向路由值注入当前插件标识
    /// </summary>
    /// <param name="values">路由值字典，引用传递</param>
    /// <param name="address">链接地址，命名路由不注入插件标识</param>
    private void InjectPluginId(ref RouteValueDictionary values, object? address)
    {
        if (address is RouteValuesAddress { RouteName: not null })
        {
            return;
        }

        var pluginId = CurrentPluginId();
        if (pluginId is not { Length: > 0 })
        {
            return;
        }

        if (values.ContainsKey(FurionDefaults.PluginRouteValueName))
        {
            return;
        }

        values = new RouteValueDictionary(values) { [FurionDefaults.PluginRouteValueName] = pluginId };
    }

    /// <summary>
    /// 读取当前插件标识
    /// </summary>
    /// <remarks>
    /// 有请求时按请求端点归属，非 HTTP 场景按环境插件标识。
    /// 两处都没有时视为宿主上下文。
    /// </remarks>
    /// <returns>插件标识，宿主上下文为空</returns>
    private string? CurrentPluginId() =>
        _httpContextAccessor.HttpContext?.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId
        ?? FurionAmbientPluginContext.GetPluginId();
}
