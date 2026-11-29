// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest.Localization;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.AspNetCore.Routing;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件 MVC 预编译视图的端到端测试
/// </summary>
/// <remarks>
/// 视图插件经真实宿主打包安装。
/// 特性路由与约定路由都要能渲染预编译视图。
/// 卸载后视图部件与视图项消失，端点失效。
/// 装载插件的容器要能回收，回收不了就登记待清理由清扫器处理。
/// </remarks>
public sealed class FurionViewsPluginTests
{
    /// <summary>
    /// 视图插件程序集简单名
    /// </summary>
    private const string PluginAssembly = "Furion.Tests.ViewsPlugin";

    /// <summary>
    /// 验证视图插件安装后特性路由与约定路由都渲染预编译视图，卸载后部件与端点失效，装载上下文回收或登记待清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ViewsPlugin_RendersViewsAndUninstallsWithoutResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            var manager = app.Services.GetRequiredService<ApplicationPartManager>();

            await using var package = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            var record = registry.Find(FurionViewsPluginTestHost.PluginId);
            await Assert.That(record is { State: FurionPluginState.Enabled }).IsTrue();

            var localizer = app.Services.GetRequiredService<IFurionManifestLocalizer>();
            await Assert.That(localizer.GetAvailableCultures(record!.InstallPath)).Contains("zh-cn");
            var localized = localizer.Resolve(record.InstallPath, record.Manifest, "zh-CN");
            await Assert.That(localized.Name).IsEqualTo("视图验收插件（简体中文）");
            await Assert.That(localized.Description).IsEqualTo("MVC 视图验收插件，含区域视图与静态资产");

            var routeTemplates = new List<string>();
            foreach (var source in app.Services.GetServices<EndpointDataSource>())
            {
                foreach (var endpoint in source.Endpoints)
                {
                    if (endpoint is RouteEndpoint route
                        && route.RoutePattern.RawText is { } template
                        && endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { PluginId: FurionViewsPluginTestHost.PluginId })
                    {
                        routeTemplates.Add(template);
                    }
                }
            }

            await Assert.That(routeTemplates).Contains("furion/views-plugin/index");
            await Assert.That(routeTemplates).Contains("furion/views-plugin/multi");
            await Assert.That(routeTemplates).Contains("furion/views-plugin/multi-alias");
            await Assert.That(routeTemplates).Contains("furion/views-plugin/Page/About/{id?}");
            await Assert.That(routeTemplates).Contains("furion/views-plugin/Page/VerbOnly/{id?}");
            await Assert.That(routeTemplates).Contains("furion/views-plugin/Blog/Index/{id?}");

            await Assert.That(manager.ApplicationParts).Contains(part => part is IRazorCompiledItemProvider && part.Name == PluginAssembly);
            var feature = new ViewsFeature();
            manager.PopulateFeature(feature);
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/views-plugin/Views/Page/Index.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/views-plugin/Views/Page/About.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/views-plugin/Areas/Blog/Views/Blog/Index.cshtml");
            feature = null!;

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            var index = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/index", cancellationToken: cancellationToken);
            await Assert.That(index).Contains("Views Plugin");
            await Assert.That(index).Contains("hello from views");
            await Assert.That(index).Contains("layout-from-views-plugin</div>");
            await Assert.That(index).Contains("partial-from-views-plugin");
            await Assert.That(index).Contains("<label for=\"Message\">");
            await Assert.That(index).Matches(@"<link rel=""stylesheet"" href=""/furion/views-plugin/app\.css\?v=[^""]+""");
            await Assert.That(index).Contains(@"<a class=""about-link"" href=""/furion/views-plugin/Page/About"">");

            var about = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/Page/About", cancellationToken: cancellationToken);
            await Assert.That(about).Contains("conventional routing");

            var verbOnly = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/Page/VerbOnly", cancellationToken: cancellationToken);
            await Assert.That(verbOnly).Contains("verb-only-root");

            var multi = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/multi", cancellationToken: cancellationToken);
            await Assert.That(multi).Contains("multi");
            var multiAlias = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/multi-alias", cancellationToken: cancellationToken);
            await Assert.That(multiAlias).Contains("multi");

            var area = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/blog/index", cancellationToken: cancellationToken);
            await Assert.That(area).Contains("area-from-views-plugin</h1>");
            await Assert.That(area).Contains("layout-from-views-plugin</div>");

            using var noRedirect = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)),
            };
            var go = await noRedirect.GetAsync("/furion/views-plugin/Page/Go", cancellationToken);
            await Assert.That(go.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
            await Assert.That(go.Headers.Location?.ToString()).IsEqualTo("/furion/views-plugin/Page/About");

            var error = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/Page/Error", cancellationToken: cancellationToken);
            await Assert.That(error).Contains("error-from-views-plugin");

            var css = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/app.css", cancellationToken: cancellationToken);
            await Assert.That(css).Contains("app.css from views-plugin */");

            var staticRoot = await TestWait.ForSuccessAsync(client, "/furion/views-plugin/index.html", cancellationToken: cancellationToken);
            await Assert.That(staticRoot).Contains("views-plugin static root");

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var assembly = pluginHost.GetAssembly(FurionViewsPluginTestHost.PluginId);
            await Assert.That(assembly).IsNotNull();
            var loadContext = new WeakReference(AssemblyLoadContext.GetLoadContext(assembly!)!);
            assembly = null;

            await registry.UninstallAsync(FurionViewsPluginTestHost.PluginId, null, cancellationToken);
            await registry.DrainReclamationsAsync(FurionViewsPluginTestHost.PluginId, cancellationToken);

            await Assert.That(registry.IsInstalled(FurionViewsPluginTestHost.PluginId)).IsFalse();
            if (Directory.Exists(record!.InstallPath))
            {
                await Assert.That(registry.PendingCleanup).Contains(id => id == FurionViewsPluginTestHost.PluginId);
            }

            await Assert.That(manager.ApplicationParts).DoesNotContain(part => part.Name == PluginAssembly);

            var afterUninstall = new ViewsFeature();
            manager.PopulateFeature(afterUninstall);
            await Assert.That(afterUninstall.ViewDescriptors).DoesNotContain(view => view.RelativePath is "/Plugins/views-plugin/Views/Page/Index.cshtml" or "/Plugins/views-plugin/Views/Page/About.cshtml");
            afterUninstall = null!;

            await AssertStatusAsync(client, "/furion/views-plugin/index", HttpStatusCode.NotFound, cancellationToken);
            using (await client.GetAsync("/furion/views-plugin/index", cancellationToken)) { }
            await AssertCollectedAsync(loadContext, cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证不含视图的程序集只创建主程序集部件
    /// </summary>
    [Test]
    public async Task CreateParts_AssemblyWithoutViews_ReturnsOnlyAssemblyPart()
    {
        var parts = FurionApplicationParts.CreateParts(typeof(FurionViewsPluginTests).Assembly);
        var part = (await Assert.That(parts).HasSingleItem())!;
        await Assert.That(part).IsTypeOf<AssemblyPart>();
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
    /// 在固定死线内断言装载上下文已被回收
    /// </summary>
    /// <remarks>
    /// 待清理登记只作为失败诊断，不能代替回收成功。
    /// </remarks>
    /// <param name="loadContext">装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertCollectedAsync(WeakReference loadContext, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (loadContext.IsAlive && DateTime.UtcNow < deadline)
        {
            TestHelpers.WaitForCollection(loadContext);
            if (loadContext.IsAlive)
            {
                await Task.Delay(200, cancellationToken);
            }
        }

        await Assert.That(loadContext.IsAlive).IsFalse().Because("The plugin load context is still alive after the reclamation deadline.");
    }
}
