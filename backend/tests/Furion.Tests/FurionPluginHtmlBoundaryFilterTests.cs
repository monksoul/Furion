// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace Furion.Tests;

/// <summary>
/// 插件视图 HTML 边界改写的测试
/// </summary>
/// <remarks>
/// 根槽视图的公开前缀不带重复斜杠。
/// </remarks>
public sealed class FurionPluginHtmlBoundaryFilterTests
{
    /// <summary>
    /// 验证插件视图响应带齐安全响应头
    /// </summary>
    [Test]
    public async Task PluginView_AppliesSecurityHeaders()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Response.Body = new MemoryStream();
        httpContext.SetEndpoint(new Endpoint(null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo")), "demo"));

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var controller = new object();
        var filterContext = new ResultExecutingContext(actionContext, new List<IFilterMetadata>(), new ViewResult(), controller);

        var filter = new FurionPluginHtmlBoundaryFilter();
        await filter.OnResultExecutionAsync(filterContext,
            () => Task.FromResult(new ResultExecutedContext(actionContext, new List<IFilterMetadata>(), new ViewResult(), controller)));

        await Assert.That(httpContext.Response.Headers["X-Frame-Options"].ToString()).IsEqualTo("SAMEORIGIN");
        await Assert.That(httpContext.Response.Headers["X-Content-Type-Options"].ToString()).IsEqualTo("nosniff");
        await Assert.That(httpContext.Response.Headers["Referrer-Policy"].ToString()).IsEqualTo("no-referrer");
    }

    /// <summary>
    /// 验证根槽视图前缀只含单个斜杠
    /// </summary>
    [Test]
    public async Task RootMountViewPrefix_IsSingleSlash()
    {
        var rootPrefix = FurionPluginHtmlBoundaryFilter.CombinePrefix(string.Empty, string.Empty);
        var pluginPrefix = FurionPluginHtmlBoundaryFilter.CombinePrefix(string.Empty, "furion/demo");

        await Assert.That(rootPrefix).IsEmpty();
        await Assert.That(rootPrefix).DoesNotContain("//");
        await Assert.That(pluginPrefix).IsEqualTo("/furion/demo");

        var rewritten = FurionPluginHtmlBoundaryRewriter.Rewrite("<a href=\"/Page/About\">About</a>", "/furion", rootPrefix, string.Empty);
        await Assert.That(rewritten).Contains("href=\"/Page/About\"")
            .Because("a root-slot view address must not become protocol-relative with a double slash.");
    }
}
