// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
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
}
