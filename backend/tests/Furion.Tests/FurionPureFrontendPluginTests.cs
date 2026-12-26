// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using Furion.Plugins.Manifest;
using FurionPack::Furion.Pack;
using System.Net;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 纯前端插件测试
/// </summary>
/// <remarks>
/// 纯前端插件只有静态产物。
/// 安装后按插件前缀提供资源，未知扩展名深链回退到入口页。
/// 卸载后目录、路由与待重启台账一并收敛。
/// </remarks>
public sealed class FurionPureFrontendPluginTests
{
    /// <summary>
    /// 验证纯前端插件提供静态资源与深链回退，卸载后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PureFrontendPlugin_ServesAssetsAndDeepLinks_AndUninstallsClean(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "static-frontend",
                Name = "static-frontend",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><title>static-frontend</title>"),
            ("wwwroot/assets/app.js", "window.staticFrontend = true;"));

        await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var asset = await host.Client.GetAsync("/furion/static-frontend/assets/app.js", cancellationToken);
        await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await asset.Content.ReadAsStringAsync(cancellationToken)).Contains("staticFrontend");

        using var deepLink = await host.Client.GetAsync("/furion/static-frontend/console/settings", cancellationToken);
        await Assert.That(deepLink.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await deepLink.Content.ReadAsStringAsync(cancellationToken)).Contains("static-frontend");

        using var dottedDeepLink = await host.Client.GetAsync(
            "/furion/static-frontend/zh-CN/packages/furion-sandbox/6.0.0-preview.34", cancellationToken);
        await Assert.That(dottedDeepLink.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await dottedDeepLink.Content.ReadAsStringAsync(cancellationToken))
            .Contains("<base href=\"/furion/static-frontend/\"");

        using var dottedTrailingSlash = await host.Client.GetAsync(
            "/furion/static-frontend/zh-CN/packages/furion-sandbox/6.0.0-preview.34/", cancellationToken);
        await Assert.That(dottedTrailingSlash.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var missingAsset = await host.Client.GetAsync("/furion/static-frontend/assets/missing.js", cancellationToken);
        await Assert.That(missingAsset.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        await host.Registry.UninstallAsync("static-frontend", null, cancellationToken);
        await host.Registry.DrainReclamationsAsync("static-frontend", cancellationToken);

        await Assert.That(Directory.Exists(Path.Combine(host.ContentRoot, "furion-plugins", "static-frontend"))).IsFalse();
        await Assert.That(host.Registry.PendingRestarts).DoesNotContain(static item => item.PluginId == "static-frontend");
        using var gone = await host.Client.GetAsync("/furion/static-frontend/index.html", cancellationToken);
        await Assert.That(gone.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// 验证纯前端样例可被打包安装后提供页面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StaticFrontendSample_PacksAndServesAfterInstall(CancellationToken cancellationToken)
    {
        var sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "Furion.Samples.StaticFrontend"));
        await Assert.That(Directory.Exists(sample)).IsTrue();
        var outputDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var output = Path.Combine(outputDirectory, "sample-static-frontend.fpkg");
            var result = await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = sample, OutputPath = output }, cancellationToken);
            await Assert.That(result.PluginId).IsEqualTo("sample-static-frontend");

            await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
            await using var stream = File.OpenRead(output);
            await host.Registry.InstallAsync(stream, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            using var index = await host.Client.GetAsync("/furion/sample-static-frontend/index.html", cancellationToken);
            await Assert.That(index.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using var asset = await host.Client.GetAsync("/furion/sample-static-frontend/assets/app.js", cancellationToken);
            await Assert.That(asset.StatusCode).IsEqualTo(HttpStatusCode.OK);

            await host.Registry.UninstallAsync("sample-static-frontend", null, cancellationToken);
            await host.Registry.DrainReclamationsAsync("sample-static-frontend", cancellationToken);
            await Assert.That(Directory.Exists(Path.Combine(host.ContentRoot, "furion-plugins", "sample-static-frontend"))).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(outputDirectory);
        }
    }
}
