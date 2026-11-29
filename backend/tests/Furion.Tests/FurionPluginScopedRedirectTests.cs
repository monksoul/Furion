// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Web;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 验证插件控制器裸重定向由边界收编到插件作用域
/// </summary>
/// <remarks>
/// 插件控制器按根视角书写 Redirect、RedirectPermanent 与 LocalRedirect。
/// 本地相对地址一律补插件槽前缀，外部绝对地址原样保留，已就位地址不重复前置。
/// </remarks>
public sealed class FurionPluginScopedRedirectTests
{
    /// <summary>
    /// 验证裸 Redirect 与 RedirectPermanent 的本地相对地址被前置插件槽前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BareRedirects_AreScopedToPluginSlot(CancellationToken cancellationToken)
    {
        var (app, baseUrl, loadContext, directory) = await StartPluginAsync(cancellationToken);
        try
        {
            using var client = NoRedirectClient();

            await AssertLocationAsync(client, baseUrl + "/furion/redirect-token/go-redirect",
                "/furion/redirect-token/account", HttpStatusCode.Redirect, cancellationToken);
            await AssertLocationAsync(client, baseUrl + "/furion/redirect-token/go-permanent",
                "/furion/redirect-token/settings", HttpStatusCode.MovedPermanently, cancellationToken);
            await AssertLocationAsync(client, baseUrl + "/furion/redirect-token/go-tilde",
                "/furion/redirect-token/home", HttpStatusCode.Redirect, cancellationToken);
            await AssertLocationAsync(client, baseUrl + "/furion/redirect-token/go-local",
                "/furion/redirect-token/local", HttpStatusCode.Redirect, cancellationToken);
        }
        finally
        {
            await StopAsync(app, loadContext, directory, cancellationToken);
        }
    }

    /// <summary>
    /// 验证外部绝对地址与已就位地址不被改写
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExternalAndAlreadyScopedRedirects_ArePreserved(CancellationToken cancellationToken)
    {
        var (app, baseUrl, loadContext, directory) = await StartPluginAsync(cancellationToken);
        try
        {
            using var client = NoRedirectClient();

            await AssertLocationAsync(client, baseUrl + "/furion/redirect-token/go-external",
                "https://external.example.com/x", HttpStatusCode.Redirect, cancellationToken);
            await AssertLocationAsync(client, baseUrl + "/furion/redirect-token/go-prefixed",
                "/furion/redirect-token/already", HttpStatusCode.Redirect, cancellationToken);
        }
        finally
        {
            await StopAsync(app, loadContext, directory, cancellationToken);
        }
    }

    /// <summary>
    /// 验证斜杠变体的本地重定向仍落在同源插件槽内，不形成外部跳转
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BackslashVariant_RemainsOriginScoped(CancellationToken cancellationToken)
    {
        var (app, baseUrl, loadContext, directory) = await StartPluginAsync(cancellationToken);
        try
        {
            using var client = NoRedirectClient();
            using var response = await client.GetAsync(baseUrl + "/furion/redirect-token/go-evil", cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
            var location = response.Headers.Location?.ToString();
            await Assert.That(location).IsNotNull();
            await Assert.That(location).StartsWith("/furion/redirect-token/");
            await Assert.That(location).DoesNotMatch("^https?://");
        }
        finally
        {
            await StopAsync(app, loadContext, directory, cancellationToken);
        }
    }

    /// <summary>
    /// 读取并断言重定向响应的 Location 与状态码
    /// </summary>
    /// <param name="client">不跟随重定向的客户端</param>
    /// <param name="url">请求地址</param>
    /// <param name="expectedLocation">期望的 Location</param>
    /// <param name="expectedStatus">期望状态码</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertLocationAsync(HttpClient client, string url, string expectedLocation, HttpStatusCode expectedStatus, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, cancellationToken);
        await Assert.That(response.StatusCode).IsEqualTo(expectedStatus);
        await Assert.That(response.Headers.Location?.ToString()).IsEqualTo(expectedLocation);
    }

    /// <summary>
    /// 创建不自动跟随重定向的客户端
    /// </summary>
    /// <returns>HTTP 客户端</returns>
    private static HttpClient NoRedirectClient() => new(new HttpClientHandler { AllowAutoRedirect = false });

    /// <summary>
    /// 启动宿主并装载返回各类重定向的插件控制器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用、基地址、装载上下文与临时目录</returns>
    private static async Task<(WebApplication App, string BaseUrl, AssemblyLoadContext LoadContext, string Directory)> StartPluginAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion();
        var app = builder.Build();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);

        var directory = TestHelpers.CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(directory, "snippets"));
        File.WriteAllText(Path.Combine(directory, "snippets", "RedirectController.cs"), """
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace RedirectTokenPlugin;

[FurionController]
[AllowAnonymous]
public sealed class RedirectController : Controller
{
    [HttpGet("/go-redirect")]
    public RedirectResult GoRedirect() => Redirect("/account");

    [HttpGet("/go-permanent")]
    public RedirectResult GoPermanent() => RedirectPermanent("/settings");

    [HttpGet("/go-tilde")]
    public RedirectResult GoTilde() => Redirect("~/home");

    [HttpGet("/go-local")]
    public LocalRedirectResult GoLocal() => LocalRedirect("/local");

    [HttpGet("/go-external")]
    public RedirectResult GoExternal() => Redirect("https://external.example.com/x");

    [HttpGet("/go-evil")]
    public RedirectResult GoEvil() => Redirect("/\\evil");

    [HttpGet("/go-prefixed")]
    public RedirectResult GoPrefixed() => Redirect("/furion/redirect-token/already");
}
""");
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
        var entry = FurionTestPluginCompiler.Compile(directory, "redirect-token", ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, entry);
        var loadContext = new FurionPluginLoadContext("redirect-token", assemblyPath);
        var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
        FurionApplicationParts.Add(app.Services, assembly);

        using var probe = NoRedirectClient();
        await WaitForEndpointAsync(probe, app.Urls.First() + "/furion/redirect-token/go-redirect", cancellationToken);

        return (app, app.Urls.First(), loadContext, directory);
    }

    /// <summary>
    /// 限时等待端点可达
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="TimeoutException">限时内端点仍不可达时抛出</exception>
    private static async Task WaitForEndpointAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync(url, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently)
            {
                return;
            }

            await Task.Delay(100, cancellationToken);
        }

        throw new TimeoutException($"Redirect endpoint '{url}' did not become reachable in time.");
    }

    /// <summary>
    /// 停止应用并清理装载上下文与临时目录
    /// </summary>
    /// <param name="app">应用</param>
    /// <param name="loadContext">装载上下文</param>
    /// <param name="directory">临时目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task StopAsync(WebApplication app, AssemblyLoadContext loadContext, string directory, CancellationToken cancellationToken)
    {
        await app.StopBoundedAsync(cancellationToken: cancellationToken);
        await app.DisposeAsync();
        loadContext.Unload();
        TestHelpers.TryDeleteDirectory(directory);
    }

    /// <summary>
    /// 验证未声明边界的 Cookie 保持原样，内核不替插件决定 Cookie 范围
    /// </summary>
    [Test]
    public async Task Cookie_WithoutBoundaryMarker_IsLeftUnchanged()
    {
        var context = CreateCookieContext("theme=dark; Path=/; Domain=example.com");
        var metadata = new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo");

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, metadata);

        var cookie = context.Response.Headers.SetCookie.ToString();
        await Assert.That(cookie).IsEqualTo("theme=dark; Path=/; Domain=example.com");
    }

    /// <summary>
    /// 验证显式宿主根边界标记保留宿主根路径
    /// </summary>
    [Test]
    public async Task Cookie_HostRootBoundary_KeepsHostRootPath()
    {
        var marker = FurionLinkBoundary.HostRoot("/");
        var context = CreateCookieContext("theme=dark; Path=" + marker + "; Domain=example.com");
        var metadata = new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo");

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, metadata);

        var cookie = context.Response.Headers.SetCookie.ToString();
        await Assert.That(cookie).Contains("Path=/")
            .Because("a host-root cookie must stay readable outside the plugin slot");
        await Assert.That(cookie).DoesNotContain("Domain=");
        await Assert.That(cookie).DoesNotContain("furion-host:");
    }

    /// <summary>
    /// 验证显式跨插件边界标记写到目标插件前缀
    /// </summary>
    [Test]
    public async Task Cookie_CrossPluginBoundary_UsesTargetPluginPrefix()
    {
        var marker = FurionLinkBoundary.Plugin("other", "/callback");
        var context = CreateCookieContext("sso=1; Path=" + marker);
        var metadata = new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo");

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, metadata);

        var cookie = context.Response.Headers.SetCookie.ToString();
        await Assert.That(cookie).Contains("Path=/furion/other/callback");
        await Assert.That(cookie).DoesNotContain("furion-plugin:");
    }

    /// <summary>
    /// 构造带 Set-Cookie 响应的上下文
    /// </summary>
    /// <param name="setCookie">响应 Set-Cookie 值</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateCookieContext(string setCookie)
    {
        var context = new DefaultHttpContext();
        context.Response.Headers.SetCookie = setCookie;
        return context;
    }
}
