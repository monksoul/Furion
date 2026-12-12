// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.AspNetCore.Routing;
using System.Net;
using System.Net.Http.Headers;

namespace Furion.Tests;

/// <summary>
/// 插件 Razor Pages 端到端测试
/// </summary>
/// <remarks>
/// 页面插件经真实宿主安装，页面挂在插件槽位并按插件根隔离。
/// 卸载后部件、视图项与端点失效，装载上下文回收。
/// 覆盖代码后置、两个同构插件与宿主后备授权策略。
/// </remarks>
public sealed class FurionPagesPluginTests
{
    /// <summary>
    /// 页面插件程序集简单名
    /// </summary>
    private const string PluginAssembly = "Furion.Tests.PagesPlugin";

    /// <summary>
    /// 页面隔离对抗插件程序集简单名
    /// </summary>
    private const string Plugin2Assembly = "Furion.Tests.PagesPlugin2";

    /// <summary>
    /// 页面插件标识
    /// </summary>
    private const string PluginId = "pages-plugin";

    /// <summary>
    /// 页面隔离对抗插件标识
    /// </summary>
    private const string Plugin2Id = "pages-plugin2";

    /// <summary>
    /// 验证页面渲染与插件槽路由，卸载后部件端点失效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PagesPlugin_RendersPagesAndUninstallsWithoutResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            var manager = app.Services.GetRequiredService<ApplicationPartManager>();

            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            var record = registry.Find(PluginId);
            await Assert.That(record is { State: FurionPluginState.Enabled }).IsTrue();

            await Assert.That(AppDomain.CurrentDomain.GetAssemblies().Any(static assembly => assembly.GetName().Name == "Furion.Tests.PagesPlugin.Rcl")).IsTrue().Because("RCL assembly was not loaded.");
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(app.Services.GetRequiredService<IFurionPluginHost>(), PluginId);

            var routeTemplates = new List<string>();
            var pluginMetadataEndpoints = 0;
            foreach (var source in app.Services.GetServices<EndpointDataSource>())
            {
                foreach (var endpoint in source.Endpoints)
                {
                    if (endpoint is not RouteEndpoint route || route.RoutePattern.RawText is not { } template)
                    {
                        continue;
                    }

                    if (endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is { PluginId: PluginId })
                    {
                        routeTemplates.Add(template);
                        pluginMetadataEndpoints++;
                    }
                }
            }

            await Assert.That(routeTemplates).Contains("/furion/pages-plugin");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Index");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/About");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Admin");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Admin/Index");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/CodeBehind");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Async");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Features/{id:int?}");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Rcl");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Blog");
            await Assert.That(routeTemplates).Contains("/furion/pages-plugin/Blog/Index");
            await Assert.That(pluginMetadataEndpoints > 0).IsTrue().Because("Page endpoints must carry plugin ownership metadata.");

            await Assert.That(manager.ApplicationParts).Contains(part => part is IRazorCompiledItemProvider && part.Name == PluginAssembly);
            var feature = new ViewsFeature();
            manager.PopulateFeature(feature);
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/pages-plugin/Pages/Index.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/pages-plugin/Pages/About.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/pages-plugin/Pages/CodeBehind.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/pages-plugin/Pages/Async.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/pages-plugin/Pages/Rcl.cshtml");
            await Assert.That(feature.ViewDescriptors).Contains(view => view.RelativePath == "/Plugins/pages-plugin/Areas/Blog/Pages/Index.cshtml");
            feature = null!;

            using var client = CreateClient(app);
            var index = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin", cancellationToken: cancellationToken);
            await Assert.That(index).Contains("hello from pages-plugin");
            await Assert.That(index).Contains("layout-from-pages-plugin</div>");
            await Assert.That(index).Contains("partial-from-pages-plugin");
            await Assert.That(index).Contains(@"href=""/furion/pages-plugin/app.css?v=");
            await Assert.That(index).Contains("/furion/pages-plugin/About");

            var about = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/About", cancellationToken: cancellationToken);
            await Assert.That(about).Contains("about-from-pages-plugin");

            var contact = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Contact/7", cancellationToken: cancellationToken);
            await Assert.That(contact).Contains("id=7");

            var admin = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Admin", cancellationToken: cancellationToken);
            await Assert.That(admin).Contains("admin-page-from-pages-plugin");

            var area = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Blog/Index", cancellationToken: cancellationToken);
            await Assert.That(area).Contains("area-page-from-pages-plugin");

            var codeBehind = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/CodeBehind", cancellationToken: cancellationToken);
            await Assert.That(codeBehind).Contains("code-behind-from-pages-plugin");
            await Assert.That(codeBehind).Contains("marker=pages-plugin");
            await Assert.That(codeBehind).Contains("assembly=" + PluginAssembly);
            await Assert.That(codeBehind).Contains("message=get-default");

            var asyncPage = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Async", cancellationToken: cancellationToken);
            await Assert.That(asyncPage).Contains("async-from-pages-plugin");
            await Assert.That(asyncPage).Contains("injected=pages-plugin");
            await Assert.That(asyncPage).Contains("tempdata=async-tempdata");

            var namedHandler = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Async?handler=Named", cancellationToken: cancellationToken);
            await Assert.That(namedHandler).Contains("tempdata=named-handler");

            var features = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Features/12?query=from-query", cancellationToken: cancellationToken);
            await Assert.That(features).Contains("query=from-query");
            await Assert.That(features).Contains("route=12");
            await Assert.That(features).Contains("filter=page-filter-ran");
            await Assert.That(features).Contains("vc-from-plugin");
            var featuresToken = await ExtractAntiForgeryToken(features);
            using var featureForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Name"] = "from-form",
                ["__RequestVerificationToken"] = featuresToken
            });
            using var featurePost = await client.PostAsync("/furion/pages-plugin/Features/12", featureForm, cancellationToken);
            await Assert.That(featurePost.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var featurePosted = await featurePost.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(featurePosted).Contains("form=from-form");

            var rcl = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/Rcl", cancellationToken: cancellationToken);
            await Assert.That(rcl).Contains("rcl-page-from-pages-plugin");
            await Assert.That(rcl).Contains("message=from-rcl");

            var css = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/app.css", cancellationToken: cancellationToken);
            await Assert.That(css).Contains("app.css from pages-plugin");

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), cancellationToken);
            await Assert.That(loadContext.IsAlive).IsFalse().Because("The page plugin load context must be collected after uninstall.");

            await Assert.That(registry.IsInstalled(PluginId)).IsFalse();
            await Assert.That(manager.ApplicationParts).DoesNotContain(part => part.Name == PluginAssembly);

            var afterUninstall = new ViewsFeature();
            manager.PopulateFeature(afterUninstall);
            await Assert.That(afterUninstall.ViewDescriptors).DoesNotContain(view => view.RelativePath.StartsWith("/Plugins/pages-plugin/", StringComparison.Ordinal));
            afterUninstall = null!;

            await TestWait.ForStatusAsync(client, "/furion/pages-plugin/About", HttpStatusCode.NotFound, cancellationToken: cancellationToken);
            await TestWait.ForStatusAsync(client, "/furion/pages-plugin/CodeBehind", HttpStatusCode.NotFound, cancellationToken: cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证代码后置页面模型来自插件程序集并按请求作用域构造
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PagesPlugins_CodeBehindPageModel_UsesPluginScopedServicePerRequest(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var packageFirst = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(packageFirst, cancellationToken)).IsTrue();
            await using var packageSecond = await TestHelpers.PackStagingAsync(Plugin2Id, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(packageSecond, cancellationToken)).IsTrue();

            using var client = CreateClient(app);

            var first = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/CodeBehind", cancellationToken: cancellationToken);
            await Assert.That(first).Contains("marker=pages-plugin");
            await Assert.That(first).Contains("assembly=" + PluginAssembly);
            await Assert.That(first).Contains("message=get-default");
            var firstInstance = await ExtractInstanceId(first);

            var sequential = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/CodeBehind", cancellationToken: cancellationToken);
            var sequentialInstance = await ExtractInstanceId(sequential);
            await Assert.That(sequentialInstance).IsNotEqualTo(firstInstance);

            var concurrentBodies = await Task.WhenAll(
                TestWait.ForSuccessAsync(client, "/furion/pages-plugin/CodeBehind", cancellationToken: cancellationToken),
                TestWait.ForSuccessAsync(client, "/furion/pages-plugin/CodeBehind", cancellationToken: cancellationToken));
            await Assert.That(await ExtractInstanceId(concurrentBodies[1])).IsNotEqualTo(await ExtractInstanceId(concurrentBodies[0]));

            var token = await ExtractAntiForgeryToken(sequential);
            using var postContent = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Message"] = "hello",
                ["__RequestVerificationToken"] = token
            });
            using var post = await client.PostAsync("/furion/pages-plugin/CodeBehind", postContent, cancellationToken);
            await Assert.That(post.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var posted = await post.Content.ReadAsStringAsync(cancellationToken);
            await Assert.That(posted).Contains("message=posted:hello");
            await Assert.That(posted).Contains("marker=pages-plugin");

            var second = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin2/CodeBehind", cancellationToken: cancellationToken);
            await Assert.That(second).Contains("code-behind-from-pages-plugin2");
            await Assert.That(second).Contains("marker=pages-plugin2");
            await Assert.That(second).Contains("assembly=" + Plugin2Assembly);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证自定义路由前缀移动页面、资产并拒绝旧前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RoutePrefix_Custom_MovesPluginRoutesAndRejectsDefaultPrefix(CancellationToken cancellationToken)
    {
        using var app = TestHelpers.CreateApp(configure: options => options.RoutePrefix = "/apps");
        await app.StartAsync(cancellationToken: cancellationToken);
        try
        {
            var registry = app.App.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = new HttpClient
            {
                BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app.App))
            };

            var routeTemplates = app.App.Services.GetServices<EndpointDataSource>()
                .SelectMany(static source => source.Endpoints)
                .OfType<RouteEndpoint>()
                .Select(static endpoint => endpoint.RoutePattern.RawText ?? string.Empty)
                .ToList();
            await Assert.That(routeTemplates).Contains("/apps/pages-plugin/About");

            var page = await TestWait.ForSuccessAsync(client, "/apps/pages-plugin/About", cancellationToken: cancellationToken);
            await Assert.That(page).Contains("about-from-pages-plugin");
            var asset = await TestWait.ForSuccessAsync(client, "/apps/pages-plugin/app.css", cancellationToken: cancellationToken);
            await Assert.That(asset).Contains("app.css from pages-plugin");
            await TestWait.ForStatusAsync(client, "/furion/pages-plugin", HttpStatusCode.NotFound, cancellationToken: cancellationToken);

            var metadata = new FurionPluginEndpointMetadata(
                PluginId,
                Mount: FurionPluginMountSlot.Admin,
                RoutePrefix: "/apps");
            await Assert.That(metadata.ScopePath("app.css")).IsEqualTo("/apps/app.css");
        }
        finally
        {
            await app.App.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证 WASM 静态资源、深链回退与插件 API 可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BlazorWasm_StaticAssetsDeepLinkAndApi_WorkUnderPluginPrefix(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = CreateClient(app);
            var boot = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/_framework/blazor.webassembly.js", cancellationToken: cancellationToken);
            await Assert.That(boot).Contains("blazor-wasm-boot");

            using var wasm = await client.GetAsync("/furion/pages-plugin/_framework/dotnet.wasm", cancellationToken);
            await Assert.That(wasm.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(wasm.Content.Headers.ContentType?.MediaType).IsEqualTo("application/wasm");

            using var bootJson = await client.GetAsync("/furion/pages-plugin/_framework/blazor.boot.json", cancellationToken);
            await Assert.That(bootJson.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(bootJson.Content.Headers.ContentType?.MediaType).IsEqualTo("application/json");

            var deepLink = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/counter", cancellationToken: cancellationToken);
            await Assert.That(deepLink).Contains("pages-plugin static root");

            var api = await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/blazor-data", cancellationToken: cancellationToken);
            await Assert.That(api).IsEqualTo("blazor-wasm-api");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证预压缩资源按编码协商 br 与 gzip 并保留内容类型
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginFrontend_PrecompressedAssets_NegotiateBrotliAndGzip(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = CreateClient(app);
            await TestWait.ForSuccessAsync(client, "/furion/pages-plugin/_framework/compressed.wasm", cancellationToken: cancellationToken);

            using var brotliRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/pages-plugin/_framework/compressed.wasm");
            brotliRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");
            using var brotliResponse = await client.SendAsync(brotliRequest, cancellationToken);
            await Assert.That(brotliResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await Assert.That(brotliResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("br");
            await Assert.That(brotliResponse.Content.Headers.ContentType?.MediaType).IsEqualTo("application/wasm");
            await Assert.That(brotliResponse.Headers.Vary).Contains("Accept-Encoding");
            var acceptEncodingCount = brotliResponse.Headers.Vary
                .SelectMany(value => value?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [])
                .Count(token => string.Equals(token, "Accept-Encoding", StringComparison.OrdinalIgnoreCase));
            await Assert.That(acceptEncodingCount).IsEqualTo(1);

            using var gzipRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/pages-plugin/_framework/compressed.wasm");
            gzipRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip");
            using var gzipResponse = await client.SendAsync(gzipRequest, cancellationToken);
            await Assert.That(gzipResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await Assert.That(gzipResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("gzip");
            await Assert.That(gzipResponse.Content.Headers.ContentType?.MediaType).IsEqualTo("application/wasm");

            using var refusedBrotliRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/pages-plugin/_framework/compressed.wasm");
            refusedBrotliRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br;q=0, gzip");
            using var refusedBrotliResponse = await client.SendAsync(refusedBrotliRequest, cancellationToken);
            await Assert.That((await Assert.That(refusedBrotliResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("gzip");

            using var preferredBrotliRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/pages-plugin/_framework/compressed.wasm");
            preferredBrotliRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip;q=0.2, br;q=0.9");
            using var preferredBrotliResponse = await client.SendAsync(preferredBrotliRequest, cancellationToken);
            await Assert.That((await Assert.That(preferredBrotliResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("br");

            using var noCompressionRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/pages-plugin/_framework/compressed.wasm");
            noCompressionRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br;q=0, gzip;q=0");
            using var noCompressionResponse = await client.SendAsync(noCompressionRequest, cancellationToken);
            await Assert.That(noCompressionResponse.Content.Headers.ContentEncoding).IsEmpty();

            using var rejectedMethodRequest = new HttpRequestMessage(HttpMethod.Post, "/furion/pages-plugin/_framework/compressed.wasm");
            rejectedMethodRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br");
            using var rejectedMethodResponse = await client.SendAsync(rejectedMethodRequest, cancellationToken);
            await Assert.That(rejectedMethodResponse.Content.Headers.ContentEncoding).IsEmpty();

            using var securityHeaderResponse = await client.GetAsync("/furion/pages-plugin/_framework/compressed.wasm", cancellationToken);
            await Assert.That((await Assert.That(securityHeaderResponse.Headers.GetValues("X-Content-Type-Options")).HasSingleItem())!).IsEqualTo("nosniff");
            await Assert.That((await Assert.That(securityHeaderResponse.Headers.GetValues("X-Frame-Options")).HasSingleItem())!).IsEqualTo("SAMEORIGIN");
            await Assert.That((await Assert.That(securityHeaderResponse.Headers.GetValues("Referrer-Policy")).HasSingleItem())!).IsEqualTo("no-referrer");
            await Assert.That((await Assert.That(securityHeaderResponse.Headers.GetValues("Permissions-Policy")).HasSingleItem())!).Contains("geolocation=()");

            var raw = await client.GetStringAsync("/furion/pages-plugin/_framework/compressed.wasm", cancellationToken);
            await Assert.That(raw).IsEqualTo("compressed-wasm-fixture");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证真实 Blazor WASM 样例包安装后站点、API 与卸载可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BlazorWasmSamplePlugin_RealPackage_WorksAndUninstalls(CancellationToken cancellationToken)
    {
        const string sampleId = "sample-blazor";
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync(sampleId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = CreateClient(app);
            var index = await TestWait.ForSuccessAsync(client, "/furion/sample-blazor/", cancellationToken: cancellationToken);
            await Assert.That(index).Contains("Furion Blazor WASM sample");
            await Assert.That(index).Contains("<base href=\"/furion/sample-blazor/\"");
            await Assert.That(index).DoesNotContain("<base href=\"/\"");

            var frameworkScript = await TestWait.ForSuccessAsync(client, "/furion/sample-blazor/_framework/blazor.webassembly.js", cancellationToken: cancellationToken);
            await Assert.That(frameworkScript).Contains("Blazor");

            var api = await TestWait.ForSuccessAsync(client, "/furion/sample-blazor/blazor-data", cancellationToken: cancellationToken);
            await Assert.That(api).Contains("hello-from-blazor-plugin-api");

            var deepLink = await TestWait.ForSuccessAsync(client, "/furion/sample-blazor/counter", cancellationToken: cancellationToken);
            await Assert.That(deepLink).Contains("Furion Blazor WASM sample");

            await registry.UninstallAsync(sampleId, null, cancellationToken);
            await registry.DrainReclamationsAsync(sampleId, cancellationToken);
            await TestWait.ForStatusAsync(client, "/furion/sample-blazor/", HttpStatusCode.NotFound, cancellationToken: cancellationToken);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证后备策略下页面默认授权且匿名页放行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FallbackPolicy_PagesRespectAuthorizationPolarity(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.AddFurion(options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
        });
        builder.Services.AddAuthorization(options => options.FallbackPolicy = options.GetPolicy(FurionDefaults.FurionPolicyName));
        using var app = builder.Build();
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = CreateClient(app);
            await TestWait.ForStatusAsync(client, "/furion/pages-plugin/Secure", HttpStatusCode.Unauthorized, cancellationToken: cancellationToken);

            using var open = await client.GetAsync("/furion/pages-plugin/Public", cancellationToken);
            await Assert.That(open.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await open.Content.ReadAsStringAsync(cancellationToken)).Contains("public-page-from-pages-plugin");

            using var secure = await client.GetAsync("/furion/pages-plugin/Secure", cancellationToken);
            await Assert.That(secure.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            using var permission = await client.GetAsync("/furion/pages-plugin/Permission", cancellationToken);
            await Assert.That(permission.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            using var unannotated = await client.GetAsync("/furion/pages-plugin/About", cancellationToken);
            await Assert.That(unannotated.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            using var asset = await client.GetAsync("/furion/pages-plugin/app.css", cancellationToken);
            await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证页面级空 <c>[Authorize]</c> 未登录返回 401
    /// </summary>
    /// <remarks>
    /// 页面类型上只写空 <c>[Authorize]</c> 时按 <c>FurionBearer</c> 方案质询。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SecuredPage_BareAuthorize_AnonymousRequest_Returns401(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            using var client = CreateClient(app);
            const string url = "/furion/pages-plugin/Secured";
            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            var status = HttpStatusCode.NotFound;
            while (DateTimeOffset.UtcNow < deadline)
            {
                using var probe = await client.GetAsync(url, cancellationToken);
                status = probe.StatusCode;
                if (status != HttpStatusCode.NotFound)
                {
                    break;
                }

                await Task.Delay(100, cancellationToken);
            }

            await Assert.That(status).IsEqualTo(HttpStatusCode.Unauthorized);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");
            using var response = await client.SendAsync(request, cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 创建带 Cookie 容器的 HTTP 客户端
    /// </summary>
    /// <param name="app">Web 宿主</param>
    /// <returns>HTTP 客户端</returns>
    private static HttpClient CreateClient(WebApplication app) => new(new HttpClientHandler { UseCookies = true, CookieContainer = new CookieContainer() })
    {
        BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app))
    };

    /// <summary>
    /// 从页面正文提取实例标识
    /// </summary>
    /// <param name="html">页面正文</param>
    /// <returns>实例标识</returns>
    private static async Task<string> ExtractInstanceId(string html)
    {
        const string marker = "instance=";
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        await Assert.That(start >= 0).IsTrue().Because("Instance id was not rendered by the code-behind page.");
        var index = start + marker.Length;
        while (index < html.Length && Uri.IsHexDigit(html[index]))
        {
            index++;
        }

        return html[(start + marker.Length)..index];
    }

    /// <summary>
    /// 从页面正文提取防伪令牌
    /// </summary>
    /// <param name="html">页面正文</param>
    /// <returns>防伪令牌</returns>
    private static async Task<string> ExtractAntiForgeryToken(string html)
    {
        const string fieldName = "__RequestVerificationToken";
        const string valueMarker = "value=\"";
        var field = html.IndexOf(fieldName, StringComparison.Ordinal);
        await Assert.That(field >= 0).IsTrue().Because("Antiforgery token field was not rendered by the code-behind page.");
        var valueStart = html.IndexOf(valueMarker, field + fieldName.Length, StringComparison.Ordinal);
        await Assert.That(valueStart >= 0).IsTrue().Because("Antiforgery token value was not rendered by the code-behind page.");
        var start = valueStart + valueMarker.Length;
        var end = html.IndexOf('"', start);
        await Assert.That(end > start).IsTrue().Because("Antiforgery token value was not terminated.");
        return html[start..end];
    }
}
