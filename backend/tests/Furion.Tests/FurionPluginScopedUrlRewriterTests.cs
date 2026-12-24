// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Manifest;
using Furion.Web;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace Furion.Tests;

/// <summary>
/// 插件作用域 URL 帮助器测试
/// </summary>
/// <remarks>
/// 静态资源地址要带端点归属插件自己的 <c>frontend.basePath</c>。
/// 多插件同时在线时不能取到别的插件的身份。
/// </remarks>
public sealed class FurionPluginScopedUrlRewriterTests
{
    /// <summary>
    /// 验证静态资源按端点归属插件拼接 <c>basePath</c>
    /// </summary>
    [Test]
    public async Task Content_MultiplePlugins_UsesEndpointPluginBasePath()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("demo", ServiceDescriptor.Singleton<IFurionPluginIdentity>(new FakeIdentity("demo", "console")));
        registry.Register("other", ServiceDescriptor.Singleton<IFurionPluginIdentity>(new FakeIdentity("other", "other-console")));
        using var host = new ServiceCollection().BuildServiceProvider();
        using var requestServices = new FurionRequestServiceProvider(host, registry);
        var httpContext = new DefaultHttpContext { RequestServices = requestServices };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

        var content = new FurionPluginScopedUrlRewriter(new RecordingUrlHelper(context), context).Content("~/app.css?v=1");

        await Assert.That(content).IsEqualTo("/resolved:~/furion/demo/console/app.css?v=1");
    }

    /// <summary>
    /// 验证插件服务作用域读取端点归属插件的 <c>basePath</c>
    /// </summary>
    [Test]
    public async Task Content_PluginServiceScope_UsesPluginBasePath()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        var identity = new FakeIdentity("demo", "console");
        var requestServices = new FurionPluginServiceScope("demo", () => host, host, new FakeIdentityProvider(identity));
        var httpContext = new DefaultHttpContext { RequestServices = requestServices };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

        var content = new FurionPluginScopedUrlRewriter(new RecordingUrlHelper(context), context).Content("~/app.css");

        await Assert.That(content).IsEqualTo("/resolved:~/furion/demo/console/app.css");
    }

    /// <summary>
    /// 验证命名路由按归属插件改写路由名且不注入插件标识
    /// </summary>
    [Test]
    public async Task Link_NamedRoute_QualifiesWithPluginId()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = host };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var inner = new RecordingUrlHelper(context);

        var result = new FurionPluginScopedUrlRewriter(inner, context).Link("my-route", new { id = 7 });

        await Assert.That(result).IsEqualTo("demo.my-route");
        var values = new RouteValueDictionary(inner.LastLinkValues);
        await Assert.That(values).DoesNotContainKey("pluginId");
        await Assert.That(values["id"]).IsEqualTo(7);
    }

    /// <summary>
    /// 验证未命名链接仍注入插件标识
    /// </summary>
    [Test]
    public async Task Link_UnnamedRoute_InjectsPluginId()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = host };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var inner = new RecordingUrlHelper(context);

        var result = new FurionPluginScopedUrlRewriter(inner, context).Link(null, new { id = 7 });

        await Assert.That(result).IsNull();
        var values = new RouteValueDictionary(inner.LastLinkValues);
        await Assert.That(values[FurionDefaults.PluginRouteValueName]).IsEqualTo("demo");
        await Assert.That(values["id"]).IsEqualTo(7);
    }

    /// <summary>
    /// 验证插件内取不到命名路由时回退宿主同名路由
    /// </summary>
    [Test]
    public async Task RouteUrl_HostRouteNameInPluginRequest_FallsBackToHostRoute()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = host };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var rewriter = new FurionPluginScopedUrlRewriter(new HostRouteOnlyUrlHelper(context), context);

        var hostRoute = rewriter.RouteUrl(new UrlRouteContext { RouteName = "host-route" });
        var scopedRoute = rewriter.RouteUrl(new UrlRouteContext { RouteName = "local-route" });

        await Assert.That(hostRoute).IsEqualTo("/host/route");
        await Assert.That(scopedRoute).IsEqualTo("demo.local-route");
    }

    /// <summary>
    /// 只认得宿主与插件各自一条命名路由的 URL 帮助器替身
    /// </summary>
    /// <param name="actionContext">动作上下文</param>
    private sealed class HostRouteOnlyUrlHelper(ActionContext actionContext) : IUrlHelper
    {
        /// <inheritdoc />
        public ActionContext ActionContext { get; } = actionContext;

        /// <inheritdoc />
        public string? Action(UrlActionContext actionContext) => actionContext.Action;

        /// <inheritdoc />
        public string? Content(string? contentPath) => contentPath;

        /// <inheritdoc />
        public bool IsLocalUrl(string? url) => true;

        /// <inheritdoc />
        public string? Link(string? routeName, object? values) => routeName;

        /// <inheritdoc />
        public string? RouteUrl(UrlRouteContext routeContext) => routeContext.RouteName switch
        {
            "demo.local-route" => "demo.local-route",
            "host-route" => "/host/route",
            _ => null
        };
    }

    /// <summary>
    /// 验证插件内取不到命名路由链接时回退宿主同名路由
    /// </summary>
    [Test]
    public async Task Link_HostRouteNameInPluginRequest_FallsBackToHostRoute()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = host };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var rewriter = new FurionPluginScopedUrlRewriter(new HostRouteOnlyLinkHelper(context), context);

        var hostRoute = rewriter.Link("host-route", null);
        var scopedRoute = rewriter.Link("local-route", null);

        await Assert.That(hostRoute).IsEqualTo("/host/route");
        await Assert.That(scopedRoute).IsNull();
    }

    /// <summary>
    /// 只认得宿主一条命名路由链接的 URL 帮助器替身
    /// </summary>
    /// <param name="actionContext">动作上下文</param>
    private sealed class HostRouteOnlyLinkHelper(ActionContext actionContext) : IUrlHelper
    {
        /// <inheritdoc />
        public ActionContext ActionContext { get; } = actionContext;

        /// <inheritdoc />
        public string? Action(UrlActionContext actionContext) => actionContext.Action;

        /// <inheritdoc />
        public string? Content(string? contentPath) => contentPath;

        /// <inheritdoc />
        public bool IsLocalUrl(string? url) => true;

        /// <inheritdoc />
        public string? Link(string? routeName, object? values) => routeName switch
        {
            "host-route" => "/host/route",
            _ => null
        };

        /// <inheritdoc />
        public string? RouteUrl(UrlRouteContext routeContext) => routeContext.RouteName;
    }

    /// <summary>
    /// 记录输入并原样加前缀的 URL 帮助器替身
    /// </summary>
    /// <param name="actionContext">动作上下文</param>
    private sealed class RecordingUrlHelper(ActionContext actionContext) : IUrlHelper
    {
        /// <inheritdoc />
        public ActionContext ActionContext { get; } = actionContext;

        /// <inheritdoc />
        public string? Action(UrlActionContext actionContext) => actionContext.Action;

        /// <inheritdoc />
        public string? Content(string? contentPath) => contentPath is null ? null : "/resolved:" + contentPath;

        /// <inheritdoc />
        public bool IsLocalUrl(string? url) => true;

        /// <summary>
        /// 最近一次链接生成传入的路由值
        /// </summary>
        public object? LastLinkValues { get; private set; }

        /// <inheritdoc />
        public string? Link(string? routeName, object? values)
        {
            LastLinkValues = values;
            return routeName;
        }

        /// <inheritdoc />
        public string? RouteUrl(UrlRouteContext routeContext) => routeContext.RouteName;
    }

    /// <summary>
    /// 测试用插件身份
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="basePath">前端资源子路径</param>
    private sealed class FakeIdentity(string pluginId, string? basePath) : IFurionPluginIdentity
    {
        /// <inheritdoc />
        public string PluginId { get; } = pluginId;

        /// <inheritdoc />
        public FurionPluginMountSlot Mount => FurionPluginMountSlot.Plugin;

        /// <inheritdoc />
        public string? BasePath { get; } = basePath;

        /// <inheritdoc />
        public string PublicPrefix => "/furion/" + PluginId;

        /// <inheritdoc />
        public bool IsInstalled => true;

        /// <inheritdoc />
        public FurionPluginManifest? Manifest => null;
    }

    /// <summary>
    /// 只返回固定身份的测试提供器
    /// </summary>
    /// <param name="identity">固定身份</param>
    private sealed class FakeIdentityProvider(IFurionPluginIdentity identity) : IFurionPluginIdentityProvider
    {
        /// <inheritdoc />
        public IFurionPluginIdentity Get(string pluginId) => identity;
    }

    /// <summary>
    /// 验证显式出站边界标记解析为最终地址
    /// </summary>
    [Test]
    public async Task BoundaryMarkers_ResolveToFinalHostAndPluginPaths()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = host };
        httpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
            "test"));
        var context = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var rewriter = new FurionPluginScopedUrlRewriter(new RecordingUrlHelper(context), context);

        var hostContent = rewriter.Content(FurionLinkBoundary.HostRoot("/health"));
        var crossContent = rewriter.Content(FurionLinkBoundary.Plugin("other", "/Page/About"));
        var hostLink = rewriter.Link(FurionLinkBoundary.HostRoot("/health"), null);

        await Assert.That(hostContent).IsEqualTo("/health");
        await Assert.That(crossContent).IsEqualTo("/furion/other/Page/About");
        await Assert.That(hostLink).IsEqualTo("/health");
    }
}
