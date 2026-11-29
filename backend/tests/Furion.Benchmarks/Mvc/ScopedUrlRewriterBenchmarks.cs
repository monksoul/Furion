// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Hosting.Mvc.Views;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace Furion.Benchmarks.Mvc;

/// <summary>
/// 插件作用域 URL 改写基准
/// </summary>
/// <remarks>
/// 测出站 URL 在插件归属请求上的改写热路径。
/// Action 与 Route 注入插件标识，Content 把 ~/ 静态资产映射到插件作用域根。
/// 内层 IUrlHelper 用假实现只回固定串，测的是改写本身的路由值拷贝与前缀拼接，不含真实路由匹配。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class ScopedUrlRewriterBenchmarks
{
    /// <summary>
    /// 被测改写器
    /// </summary>
    private FurionPluginScopedUrlRewriter _rewriter = default!;

    /// <summary>
    /// 动作上下文
    /// </summary>
    private ActionContext _actionContext = default!;

    /// <summary>
    /// 构造带插件端点元数据的动作上下文与改写器
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var metadata = new FurionPluginEndpointMetadata(PluginId: "acme-bench");
        var endpoint = new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "plugin-probe");
        var httpContext = new DefaultHttpContext();
        httpContext.SetEndpoint(endpoint);

        _actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        _rewriter = new FurionPluginScopedUrlRewriter(new StubUrlHelper(), _actionContext);
    }

    /// <summary>
    /// 改写一个动作 URL，向路由值注入插件标识
    /// </summary>
    /// <returns>改写后的动作 URL</returns>
    [Benchmark(Baseline = true)]
    public string? Action() => _rewriter.Action(new UrlActionContext { Action = "Index", Controller = "Home" });

    /// <summary>
    /// 改写一个静态资产内容路径，映射到插件作用域根
    /// </summary>
    /// <returns>改写后的内容路径</returns>
    [Benchmark]
    public string? Content() => _rewriter.Content("~/css/site.css");

    /// <summary>
    /// 按命名路由生成链接，向路由值注入插件标识
    /// </summary>
    /// <returns>改写后的链接</returns>
    [Benchmark]
    public string? Link() => _rewriter.Link("plugin-route", new { controller = "Home", action = "Index" });

    /// <summary>
    /// 只回固定串的假 URL 帮助器，测改写本身
    /// </summary>
    private sealed class StubUrlHelper : IUrlHelper
    {
        /// <inheritdoc />
        public ActionContext ActionContext { get; } = default!;

        /// <inheritdoc />
        public string? Action(UrlActionContext actionContext) => "/home/index";

        /// <inheritdoc />
        public string? RouteUrl(UrlRouteContext routeContext) => "/route";

        /// <inheritdoc />
        public string? Content(string? contentPath) => contentPath;

        /// <inheritdoc />
        public string? Link(string? routeName, object? values) => "/link";

        /// <inheritdoc />
        public bool IsLocalUrl(string? url) => true;
    }
}
