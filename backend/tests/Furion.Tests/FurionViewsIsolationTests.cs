// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Net;
using System.Text.RegularExpressions;

namespace Furion.Tests;

/// <summary>
/// 插件视图与静态资产跨插件隔离的对抗测试
/// </summary>
/// <remarks>
/// 两个结构相同的插件用完全一样的控制器名、动作名、视图路径与资产文件名。
/// 只有正文内容不同。
/// 加载后各自请求只命中本插件的视图、布局与静态资产。
/// 卸载其中一个后另一个不受影响。
/// </remarks>
public sealed partial class FurionViewsIsolationTests
{
    /// <summary>
    /// 匹配一号插件布局中带版本哈希的 app.css 链接，捕获括号内的完整 href
    /// </summary>
    [GeneratedRegex(@"href=""(/furion/views-plugin/app\.css\?v=[^""]+)""")]
    private static partial Regex FirstCssVersionedRegex();

    /// <summary>
    /// 匹配二号插件布局中带版本哈希的 app.css 链接，捕获括号内的完整 href
    /// </summary>
    [GeneratedRegex(@"href=""(/furion/views-plugin2/app\.css\?v=[^""]+)""")]
    private static partial Regex SecondCssVersionedRegex();

    /// <summary>
    /// 验证同构双插件视图、布局、静态资产各自命中，卸载其一后另一个仍正常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TwoIsomorphicPlugins_ViewsLayoutAssetsStayIsolated(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await using var package1 = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package1, cancellationToken)).IsTrue();
            await using var package2 = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.Plugin2Id, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package2, cancellationToken)).IsTrue();

            await Assert.That(registry.Find(FurionViewsPluginTestHost.PluginId) is { State: FurionPluginState.Enabled }).IsTrue();
            await Assert.That(registry.Find(FurionViewsPluginTestHost.Plugin2Id) is { State: FurionPluginState.Enabled }).IsTrue();

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            using var redirectClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };

            var first = await WaitForContentAsync(client, "/furion/views-plugin/index", cancellationToken);
            await Assert.That(first).Contains("Views Plugin");
            await Assert.That(first).Contains("hello from views");
            await Assert.That(first).Contains("layout-from-views-plugin</div>");
            await Assert.That(first).Contains("partial-from-views-plugin</div>");
            await Assert.That(first).DoesNotContain("partial-from-views-plugin-two");
            await Assert.That(first).Contains("<label for=\"Message\">");
            var firstCssMatch = FirstCssVersionedRegex().Match(first);
            await Assert.That(firstCssMatch.Success).IsTrue().Because("asp-append-version should produce versioned css href");
            var firstCssVersioned = await WaitForContentAsync(client, firstCssMatch.Groups[1].Value, cancellationToken);
            await Assert.That(firstCssVersioned).Contains("app.css from views-plugin */");
            await Assert.That(first).Contains("<a class=\"about-link\" href=\"/furion/views-plugin/Page/About\">");
            await Assert.That(first).DoesNotContain("class=\"about-link\" href=\"/furion/views-plugin2/Page/About\"");
            await Assert.That(first).DoesNotContain("href=\"/furion/views-plugin2/app.css\"");
            await Assert.That(first).DoesNotContain("layout-from-views-plugin-two");

            var second = await WaitForContentAsync(client, "/furion/views-plugin2/index", cancellationToken);
            await Assert.That(second).Contains("Views Plugin Two");
            await Assert.That(second).Contains("hello from views two");
            await Assert.That(second).Contains("layout-from-views-plugin-two</div>");
            await Assert.That(second).Contains("partial-from-views-plugin-two</div>");
            await Assert.That(second).DoesNotContain("partial-from-views-plugin</div>");
            await Assert.That(second).Contains("<label for=\"Message\">");
            var secondCssMatch = SecondCssVersionedRegex().Match(second);
            await Assert.That(secondCssMatch.Success).IsTrue().Because("asp-append-version should produce versioned css href");
            var secondCssVersioned = await WaitForContentAsync(client, secondCssMatch.Groups[1].Value, cancellationToken);
            await Assert.That(secondCssVersioned).Contains("app.css from views-plugin-two */");
            await Assert.That(second).Contains("<a class=\"about-link\" href=\"/furion/views-plugin2/Page/About\">");
            await Assert.That(second).DoesNotContain("href=\"/furion/views-plugin/Page/About\"");
            await Assert.That(second).DoesNotContain("layout-from-views-plugin</div>");

            var firstError = await WaitForContentAsync(client, "/furion/views-plugin/Page/Error", cancellationToken);
            await Assert.That(firstError).Contains("error-from-views-plugin</h1>");
            await Assert.That(firstError).DoesNotContain("error-from-views-plugin-two");

            var secondError = await WaitForContentAsync(client, "/furion/views-plugin2/Page/Error", cancellationToken);
            await Assert.That(secondError).Contains("error-from-views-plugin-two</h1>");
            await Assert.That(secondError).DoesNotContain("error-from-views-plugin</h1>");

            var firstArea = await WaitForContentAsync(client, "/furion/views-plugin/blog/index", cancellationToken);
            await Assert.That(firstArea).Contains("area-from-views-plugin</h1>");
            await Assert.That(firstArea).DoesNotContain("area-from-views-plugin2");
            await Assert.That(firstArea).Contains("layout-from-views-plugin</div>");

            var secondArea = await WaitForContentAsync(client, "/furion/views-plugin2/blog/index", cancellationToken);
            await Assert.That(secondArea).Contains("area-from-views-plugin2</h1>");
            await Assert.That(secondArea).DoesNotContain("area-from-views-plugin</h1>");
            await Assert.That(secondArea).Contains("layout-from-views-plugin-two</div>");

            var firstCss = await WaitForContentAsync(client, "/furion/views-plugin/app.css", cancellationToken);
            await Assert.That(firstCss).Contains("app.css from views-plugin */");
            await Assert.That(firstCss).DoesNotContain("two");

            var secondCss = await WaitForContentAsync(client, "/furion/views-plugin2/app.css", cancellationToken);
            await Assert.That(secondCss).Contains("app.css from views-plugin-two */");
            await Assert.That(secondCss).DoesNotContain("from views-plugin */");

            await registry.UninstallAsync(FurionViewsPluginTestHost.PluginId, null, cancellationToken);

            var afterUninstall = await WaitForContentAsync(client, "/furion/views-plugin2/index", cancellationToken);
            await Assert.That(afterUninstall).Contains("Views Plugin Two");
            await Assert.That(afterUninstall).Contains("layout-from-views-plugin-two");

            var afterUninstallCss = await WaitForContentAsync(client, "/furion/views-plugin2/app.css", cancellationToken);
            await Assert.That(afterUninstallCss).Contains("app.css from views-plugin-two");

            await AssertStatusAsync(client, "/furion/views-plugin/index", HttpStatusCode.NotFound, cancellationToken);
            await AssertStatusAsync(client, "/furion/views-plugin/Page/Error", HttpStatusCode.NotFound, cancellationToken);
            await AssertStatusAsync(client, "/furion/views-plugin/app.css", HttpStatusCode.NotFound, cancellationToken);
            await AssertStatusAsync(client, "/furion/views-plugin/blog/index", HttpStatusCode.NotFound, cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证插件作用域 URL 组合层，LinkGenerator、LocalRedirect、RedirectToAction 全部带插件前缀且往返命中本插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginScopedUrlComposition_LinkLocalRedirect_RedirectToAction_StayInPlugin(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await using var package1 = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package1, cancellationToken)).IsTrue();
            await using var package2 = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.Plugin2Id, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package2, cancellationToken)).IsTrue();

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            using var redirectClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };

            var link1 = await WaitForContentAsync(client, "/furion/views-plugin/Page/LinkGen", cancellationToken);
            await Assert.That(link1).IsEqualTo("/furion/views-plugin/Page/About");
            var link2 = await WaitForContentAsync(client, "/furion/views-plugin2/Page/LinkGen", cancellationToken);
            await Assert.That(link2).IsEqualTo("/furion/views-plugin2/Page/About");

            using var redirect1 = await redirectClient.GetAsync("/furion/views-plugin/Page/Go", cancellationToken);
            await Assert.That(redirect1.StatusCode).IsEqualTo(HttpStatusCode.Found);
            await Assert.That(redirect1.Headers.Location?.ToString()).IsEqualTo("/furion/views-plugin/Page/About");
            using var follow1 = await client.GetAsync(redirect1.Headers.Location!, cancellationToken);
            await Assert.That(follow1.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await follow1.Content.ReadAsStringAsync(cancellationToken)).Contains("conventional routing");

            using var redirect2 = await redirectClient.GetAsync("/furion/views-plugin2/Page/Go", cancellationToken);
            await Assert.That(redirect2.StatusCode).IsEqualTo(HttpStatusCode.Found);
            await Assert.That(redirect2.Headers.Location?.ToString()).IsEqualTo("/furion/views-plugin2/Page/About");

            using var localRedirect1 = await redirectClient.GetAsync("/furion/views-plugin/Page/LocalGo", cancellationToken);
            await Assert.That(localRedirect1.StatusCode).IsEqualTo(HttpStatusCode.Found);
            await Assert.That(localRedirect1.Headers.Location?.ToString()).IsEqualTo("/furion/views-plugin/index");
            using var localFollow1 = await client.GetAsync(localRedirect1.Headers.Location!, cancellationToken);
            await Assert.That(localFollow1.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await localFollow1.Content.ReadAsStringAsync(cancellationToken)).Contains("hello from views");

            using var localRedirect2 = await redirectClient.GetAsync("/furion/views-plugin2/Page/LocalGo", cancellationToken);
            await Assert.That(localRedirect2.StatusCode).IsEqualTo(HttpStatusCode.Found);
            await Assert.That(localRedirect2.Headers.Location?.ToString()).IsEqualTo("/furion/views-plugin2/index");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证约定控制器视图里的 asp-action 与控制器里的 RedirectToAction 都生成插件前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConventionalController_ActionLinkAndRedirect_UsePluginPrefix(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            using var redirectClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };

            var home = await WaitForContentAsync(client, "/furion/views-plugin/Home/Index", cancellationToken);
            await Assert.That(home).Contains("<a class=\"home-back-link\" href=\"/furion/views-plugin/Home/Back\">");

            using var back = await redirectClient.GetAsync("/furion/views-plugin/Home/Back", cancellationToken);
            await Assert.That(back.StatusCode).IsEqualTo(HttpStatusCode.Found);
            await Assert.That(back.Headers.Location?.ToString()).IsEqualTo("/furion/views-plugin/Home/Index");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 限时等到请求返回正文
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">请求路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应正文</returns>
    private static async Task<string> WaitForContentAsync(HttpClient client, string path, CancellationToken cancellationToken)
    {
        string body = string.Empty;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var response = await client.GetAsync(path, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadAsStringAsync(cancellationToken);
            }

            await Task.Delay(100, cancellationToken);
        }

        Assert.Fail($"Request {path} did not return success in time. Last body: {body}");
        return body;
    }

    /// <summary>
    /// 限时等到请求返回预期状态码
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">请求路径</param>
    /// <param name="expected">预期状态码</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertStatusAsync(HttpClient client, string path, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        var status = HttpStatusCode.OK;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var response = await client.GetAsync(path, cancellationToken);
            status = response.StatusCode;
            if (status == expected)
            {
                return;
            }

            await Task.Delay(100, cancellationToken);
        }

        await Assert.That(status).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证视图里的根视角地址与显式跨插件地址在响应写出前完成拼接
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ViewBareHrefAndCrossPluginLink_AreBoundaryStitched(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            var html = await WaitForContentAsync(client, "/furion/views-plugin/index", cancellationToken);

            await Assert.That(html).Contains("class=\"bare-link\" href=\"/furion/views-plugin/Page/About\"")
                .Because("bare root-relative view hrefs must be stitched to the plugin slot");
            await Assert.That(html).Contains("class=\"cross-plugin-link\" href=\"/furion/views-plugin2/Page/About\"")
                .Because("an explicit cross-plugin boundary in Url.Content must resolve to the target plugin slot");
            await Assert.That(html).Contains("class=\"host-root-link\" href=\"/health\"")
                .Because("an explicit host-root boundary must stay outside the plugin slot");
            await Assert.That(html).Contains("class=\"marker-bare-link\" href=\"/furion/views-plugin2/Page/About\"");
            await Assert.That(html).DoesNotContain("furion-plugin:", StringComparison.Ordinal);
            await Assert.That(html).DoesNotContain("furion-host:", StringComparison.Ordinal);

            await registry.UninstallAsync(FurionViewsPluginTestHost.PluginId, null, cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
