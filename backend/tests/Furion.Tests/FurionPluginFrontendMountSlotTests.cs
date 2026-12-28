// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.IO.Compression;
using System.Net;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件前端挂载槽位测试
/// </summary>
/// <remarks>
/// 插件前端只在自己挂载的前缀下提供静态文件。
/// 根槽挂在宿主根地址，管理槽挂在统一路由前缀根地址。
/// </remarks>
public sealed class FurionPluginFrontendMountSlotTests
{
    /// <summary>
    /// 验证普通插件槽在插件前缀下提供相对资源与深链回退
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginSlot_RelativeAssetsAndDeepLinks_AreServedUnderPluginPrefix(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "portal-site",
                Name = "portal-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html",
                "<!DOCTYPE html><html><head><title>portal-site</title></head><body><a href=\"docs/guide/\">指南</a><script src=\"assets/app.js\"></script></body></html>"),
            ("wwwroot/assets/app.js", "window.portalSite = true;"),
            ("wwwroot/docs/[[...slug]]/page.js", "window.nextRouteChunk = true;"));

        await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var entry = await host.Client.GetAsync("/furion/portal-site/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await entry.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(html).Contains("<base href=\"/furion/portal-site/\">");
        await Assert.That(html).Contains("href=\"docs/guide/\"");

        using var asset = await host.Client.GetAsync("/furion/portal-site/assets/app.js", cancellationToken);
        await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await asset.Content.ReadAsStringAsync(cancellationToken)).Contains("portalSite");

        using var chunk = await host.Client.GetAsync("/furion/portal-site/docs/%5B%5B...slug%5D%5D/page.js", cancellationToken);
        await Assert.That(chunk.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await chunk.Content.ReadAsStringAsync(cancellationToken)).Contains("nextRouteChunk");

        using var deepLink = await host.Client.GetAsync("/furion/portal-site/docs/guide/", cancellationToken);
        await Assert.That(deepLink.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await deepLink.Content.ReadAsStringAsync(cancellationToken)).Contains("<base href=\"/furion/portal-site/\">");

        using var rootAsset = await host.Client.GetAsync("/assets/app.js", cancellationToken);
        await Assert.That(rootAsset.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        using var rootLink = await host.Client.GetAsync("/docs/guide/", cancellationToken);
        await Assert.That(rootLink.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// 验证自定义路由前缀下插件前端只在该前缀下提供
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginSlot_CustomRoutePrefix_ServesOnlyUnderPrefixedAddress(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.RoutePrefix = "/studio");
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "portal-site",
                Name = "portal-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>portal-site</title></head><body>home</body></html>"),
            ("wwwroot/assets/app.js", "window.studioSite = true;"));

        await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var entry = await host.Client.GetAsync("/studio/portal-site/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await entry.Content.ReadAsStringAsync(cancellationToken)).Contains("<base href=\"/studio/portal-site/\">");

        using var asset = await host.Client.GetAsync("/studio/portal-site/assets/app.js", cancellationToken);
        await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var rootAsset = await host.Client.GetAsync("/assets/app.js", cancellationToken);
        await Assert.That(rootAsset.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// 验证根槽前端在宿主根地址提供静态资源并注入根基址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootMount_FrontendAssets_AreServedAtHostRoot(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.PluginHost.DeveloperScanEnabled = false);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "root-site",
                Name = "root-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Root,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>root-site</title></head><body>root</body></html>"),
            ("wwwroot/assets/root.js", "window.rootMount = true;"));

        await host.Registry.InstallAsync(package,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);

        using var entry = await host.Client.GetAsync("/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await entry.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(html).Contains("root-site");
        await Assert.That(html).Contains("<base href=\"/\">");

        using var asset = await host.Client.GetAsync("/assets/root.js", cancellationToken);
        await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await asset.Content.ReadAsStringAsync(cancellationToken)).Contains("window.rootMount");
    }

    /// <summary>
    /// 验证管理槽前端在统一路由前缀根地址提供静态资源
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AdminMount_FrontendAssets_AreServedAtRoutePrefixRoot(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.PluginHost.DeveloperScanEnabled = false);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "admin-console",
                Name = "admin-console",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Admin,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>admin-console</title></head><body>admin</body></html>"),
            ("wwwroot/assets/admin.js", "window.adminMount = true;"));

        await host.Registry.InstallAsync(package,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);

        using var entry = await host.Client.GetAsync("/furion/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await entry.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(html).Contains("admin-console");
        await Assert.That(html).Contains("<base href=\"/furion/\">");

        using var asset = await host.Client.GetAsync("/furion/assets/admin.js", cancellationToken);
        await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await asset.Content.ReadAsStringAsync(cancellationToken)).Contains("window.adminMount");
    }

    /// <summary>
    /// 验证三个槽位的文本资源按请求编码动态压缩
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FrontendSlots_TextAssets_AreCompressedByAcceptEncoding(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.PluginHost.DeveloperScanEnabled = false);
        const string script = "window.compressionFixture = '....................';";
        using var pluginPackage = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "zip-plugin",
                Name = "zip-plugin",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>zip-plugin</title></head><body></body></html>"),
            ("wwwroot/assets/app.js", script));
        using var rootPackage = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "zip-root",
                Name = "zip-root",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Root,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>zip-root</title></head><body></body></html>"),
            ("wwwroot/assets/root.js", script));
        using var adminPackage = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "zip-admin",
                Name = "zip-admin",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Admin,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>zip-admin</title></head><body></body></html>"),
            ("wwwroot/assets/admin.js", script));

        await host.Registry.InstallAsync(pluginPackage, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await host.Registry.InstallAsync(rootPackage,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);
        await host.Registry.InstallAsync(adminPackage,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);

        foreach (var path in new[] { "/furion/zip-plugin/assets/app.js", "/assets/root.js", "/furion/assets/admin.js" })
        {
            using var plainRequest = new HttpRequestMessage(HttpMethod.Get, path);
            using var plainResponse = await host.Client.SendAsync(plainRequest, cancellationToken);
            await Assert.That(plainResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(plainResponse.Content.Headers.ContentEncoding).IsEmpty();
            await Assert.That(await plainResponse.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo(script);

            using var brotliRequest = new HttpRequestMessage(HttpMethod.Get, path);
            brotliRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");
            using var brotliResponse = await host.Client.SendAsync(brotliRequest, cancellationToken);
            await Assert.That(brotliResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await Assert.That(brotliResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("br");
            await Assert.That(brotliResponse.Headers.Vary).Contains("Accept-Encoding");
            await Assert.That(await DecodeAsync(brotliResponse, static stream => new BrotliStream(stream, CompressionMode.Decompress), cancellationToken)).IsEqualTo(script);

            using var gzipRequest = new HttpRequestMessage(HttpMethod.Get, path);
            gzipRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip");
            using var gzipResponse = await host.Client.SendAsync(gzipRequest, cancellationToken);
            await Assert.That(gzipResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await Assert.That(gzipResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("gzip");
            await Assert.That(await DecodeAsync(gzipResponse, static stream => new GZipStream(stream, CompressionMode.Decompress), cancellationToken)).IsEqualTo(script);

            using var zstdRequest = new HttpRequestMessage(HttpMethod.Get, path);
            zstdRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "zstd");
            using var zstdResponse = await host.Client.SendAsync(zstdRequest, cancellationToken);
            await Assert.That(zstdResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That((await Assert.That(zstdResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("zstd");
        }
    }

    /// <summary>
    /// 验证默认缓存策略按声明写入 HTML 与长期缓存响应头
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DefaultCachePolicy_PluginSlot_WritesNoCacheAndImmutableHeaders(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "cache-site",
                Name = "cache-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend
                {
                    Path = "wwwroot",
                    Entry = "index.html",
                    BasePath = "ui",
                    ImmutablePaths = ["_next/static/", "app.css"]
                }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>cache-site</title></head><body></body></html>"),
            ("wwwroot/_next/static/chunk.js", "window.chunk = true;"),
            ("wwwroot/app.css", "body { color: red; }"),
            ("wwwroot/app.css.br", "fake-brotli"),
            ("wwwroot/other.js", "window.other = true;"));

        await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var entry = await host.Client.GetAsync("/furion/cache-site/ui/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(entry)).IsEqualTo("no-cache");

        using var routeFallback = await host.Client.GetAsync("/furion/cache-site/ui/docs/guide/", cancellationToken);
        await Assert.That(routeFallback.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(routeFallback)).IsEqualTo("no-cache");

        using var directoryAsset = await host.Client.GetAsync("/furion/cache-site/ui/_next/static/chunk.js", cancellationToken);
        await Assert.That(directoryAsset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(directoryAsset)).IsEqualTo("public, max-age=31536000, immutable");

        using var exactAsset = await host.Client.GetAsync("/furion/cache-site/ui/app.css?v=20261228", cancellationToken);
        await Assert.That(exactAsset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(exactAsset)).IsEqualTo("public, max-age=31536000, immutable");

        using var compressedRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/cache-site/ui/app.css");
        compressedRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br");
        using var compressedResponse = await host.Client.SendAsync(compressedRequest, cancellationToken);
        await Assert.That(compressedResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await Assert.That(compressedResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("br");
        await Assert.That(CacheControlOf(compressedResponse)).IsEqualTo("public, max-age=31536000, immutable");

        using var plainAsset = await host.Client.GetAsync("/furion/cache-site/ui/other.js", cancellationToken);
        await Assert.That(plainAsset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(plainAsset)).IsEqualTo(string.Empty);
    }

    /// <summary>
    /// 验证根槽与管理槽按默认策略写入缓存头
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DefaultCachePolicy_RootAndAdminSlots_WriteNoCacheAndImmutableHeaders(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.PluginHost.DeveloperScanEnabled = false);
        using var rootPackage = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "cache-root",
                Name = "cache-root",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Root,
                Frontend = new FurionPluginFrontend
                {
                    Path = "wwwroot",
                    Entry = "index.html",
                    ImmutablePaths = ["_next/static/"]
                }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>cache-root</title></head><body></body></html>"),
            ("wwwroot/_next/static/root.js", "window.rootImmutable = true;"),
            ("wwwroot/assets/root.js", "window.rootPlain = true;"));
        using var adminPackage = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "cache-admin",
                Name = "cache-admin",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Admin,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>cache-admin</title></head><body></body></html>"),
            ("wwwroot/assets/admin.js", "window.adminPlain = true;"));

        await host.Registry.InstallAsync(rootPackage,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);
        await host.Registry.InstallAsync(adminPackage,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);

        using var rootEntry = await host.Client.GetAsync("/", cancellationToken);
        await Assert.That(rootEntry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(rootEntry)).IsEqualTo("no-cache");

        using var deepLinkRequest = new HttpRequestMessage(HttpMethod.Get, "/deep/page");
        deepLinkRequest.Headers.TryAddWithoutValidation("Accept", "text/html");
        using var deepLink = await host.Client.SendAsync(deepLinkRequest, cancellationToken);
        await Assert.That(deepLink.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(deepLink)).IsEqualTo("no-cache");

        using var rootImmutable = await host.Client.GetAsync("/_next/static/root.js", cancellationToken);
        await Assert.That(rootImmutable.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(rootImmutable)).IsEqualTo("public, max-age=31536000, immutable");

        using var rootPlain = await host.Client.GetAsync("/assets/root.js", cancellationToken);
        await Assert.That(rootPlain.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(rootPlain)).IsEqualTo(string.Empty);

        using var adminEntry = await host.Client.GetAsync("/furion/", cancellationToken);
        await Assert.That(adminEntry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(adminEntry)).IsEqualTo("no-cache");

        using var adminPlain = await host.Client.GetAsync("/furion/assets/admin.js", cancellationToken);
        await Assert.That(adminPlain.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(CacheControlOf(adminPlain)).IsEqualTo(string.Empty);
    }

    /// <summary>
    /// 验证禁止缓存策略优先于长期缓存声明
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NoStoreCachePolicy_PluginSlot_OverridesImmutablePaths(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "no-store-site",
                Name = "no-store-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend
                {
                    Path = "wwwroot",
                    Entry = "index.html",
                    CachePolicy = FurionPluginFrontend.NoStoreCachePolicy,
                    ImmutablePaths = ["_next/static/"]
                }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>no-store-site</title></head><body></body></html>"),
            ("wwwroot/_next/static/chunk.js", "window.chunk = true;"));

        await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var entry = await host.Client.GetAsync("/furion/no-store-site/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(entry.Headers.CacheControl?.NoStore).IsTrue();

        using var chunk = await host.Client.GetAsync("/furion/no-store-site/_next/static/chunk.js", cancellationToken);
        await Assert.That(chunk.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(chunk.Headers.CacheControl?.NoStore).IsTrue();
    }

    /// <summary>
    /// 验证声明根路径改写的插件前端改写 HTML 与 CSS 并跳过预压缩 CSS
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RewritePaths_PluginSlot_RewritesHtmlAndCssAndSkipsPrecompressedCss(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "rewrite-site",
                Name = "rewrite-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend
                {
                    Path = "wwwroot",
                    Entry = "index.html",
                    BasePath = "ui",
                    RewritePaths = ["/_next/", "/docs/", "/assets/"]
                }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>rewrite-site</title><link rel=\"stylesheet\" href=\"/assets/app.css\"></head><body><script src=\"/_next/static/app.js\"></script><a href=\"/docs/guide\">guide</a><script>var keep = \"/_next/static/app.js\";</script></body></html>"),
            ("wwwroot/_next/static/app.js", "window.rewritten = true;"),
            ("wwwroot/assets/app.css", ".hero { background: url(/assets/bg.png); }"),
            ("wwwroot/assets/bg.png", "png"),
            ("wwwroot/assets/app.css.br", "stale-precompressed"));

        await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var entry = await host.Client.GetAsync("/furion/rewrite-site/ui/", cancellationToken);
        await Assert.That(entry.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var html = await entry.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(html).Contains("src=\"/furion/rewrite-site/ui/_next/static/app.js\"");
        await Assert.That(html).Contains("href=\"/furion/rewrite-site/ui/assets/app.css\"");
        await Assert.That(html).Contains("href=\"/furion/rewrite-site/ui/docs/guide\"");
        await Assert.That(html).Contains("var keep = \"/_next/static/app.js\";");

        using var script = await host.Client.GetAsync("/furion/rewrite-site/ui/_next/static/app.js", cancellationToken);
        await Assert.That(script.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var css = await host.Client.GetAsync("/furion/rewrite-site/ui/assets/app.css", cancellationToken);
        await Assert.That(css.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await css.Content.ReadAsStringAsync(cancellationToken)).Contains("url(/furion/rewrite-site/ui/assets/bg.png)");

        using var compressedRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/rewrite-site/ui/assets/app.css");
        compressedRequest.Headers.TryAddWithoutValidation("Accept-Encoding", "br");
        using var compressedResponse = await host.Client.SendAsync(compressedRequest, cancellationToken);
        await Assert.That(compressedResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await Assert.That(compressedResponse.Content.Headers.ContentEncoding).HasSingleItem())!).IsEqualTo("br");
        var compressedCss = await DecodeAsync(compressedResponse, static stream => new BrotliStream(stream, CompressionMode.Decompress), cancellationToken);
        await Assert.That(compressedCss).Contains("url(/furion/rewrite-site/ui/assets/bg.png)");
        await Assert.That(compressedCss).DoesNotContain("stale-precompressed");
    }

    /// <summary>
    /// 读取响应的缓存头原文
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <returns>缓存头值，缺失时为空字符串</returns>
    private static string CacheControlOf(HttpResponseMessage response)
        => response.Headers.TryGetValues("Cache-Control", out var values) ? string.Join(", ", values) : string.Empty;

    /// <summary>
    /// 按指定解压流读取响应文本
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <param name="wrap">解压流包装</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>解压后的文本</returns>
    private static async Task<string> DecodeAsync(HttpResponseMessage response, Func<Stream, Stream> wrap, CancellationToken cancellationToken)
    {
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var decoded = wrap(body);
        using var reader = new StreamReader(decoded);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
