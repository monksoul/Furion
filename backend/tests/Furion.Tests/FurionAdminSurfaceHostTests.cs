// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Manifest.Localization;
using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件管理面真实宿主测试
/// </summary>
/// <remarks>
/// 控制器接真实注册中心、真实清单本地化与真实受信库，不用桩。
/// 覆盖列表、详情、批准作者、卸载后归零。
/// </remarks>
public sealed class FurionAdminSurfaceHostTests
{
    /// <summary>
    /// 验证真实宿主管理面能看到插件、批准作者并随卸载归零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AdminSurface_OnRealHost_ListsDetailsApprovesAndUninstalls(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        try
        {
            using var app = TestHelpers.CreateApp(contentRoot);
            await app.StartAsync(cancellationToken: cancellationToken);

            foreach (var id in new[] { "admin-alpha", "admin-beta" })
            {
                using var package = FrontendPackage(id);
                await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            }

            var controller = CreateController(app.App.Services);
            var list = (await Assert.That((await Assert.That(controller.List()).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
            await Assert.That(list.Items.Select(static row => row.PluginId).OrderBy(static id => id, StringComparer.Ordinal)).IsEquivalentTo(["admin-alpha", "admin-beta"], CollectionOrdering.Matching);
            foreach (var row in list.Items)
            {
                await Assert.That(row.IconUrl).IsEqualTo("/furion/" + row.PluginId + "/assets/icon.svg");
            }

            var detail = (await Assert.That((await Assert.That(controller.Detail("admin-alpha")).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
            await Assert.That(detail.About.Homepage).IsEqualTo("https://example.com/admin-alpha");
            await Assert.That(detail.About.IconUrl).IsEqualTo("/furion/admin-alpha/assets/icon.svg");

            var fingerprint = new string('A', 64);
            var approved = (await Assert.That((await Assert.That(
                await controller.ApproveTrustedAuthor(new FurionSandboxApproveAuthorRequest(fingerprint, "real"), cancellationToken)).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxTrustedAuthorRow>())!;
            await Assert.That(approved.ApprovedBy).IsEqualTo("alice");
            await Assert.That(app.App.Services.GetRequiredService<IFurionPluginAdministration>().TrustedAuthors).Contains(entry => entry.Fingerprint == fingerprint && entry.ApprovedBy == "alice");
            await Assert.That(File.Exists(Path.Combine(contentRoot, "furion-data", "trust", "authorized-keys.json"))).IsTrue();

            await app.Registry.UninstallAsync("admin-alpha", null, cancellationToken);
            await app.Registry.UninstallAsync("admin-beta", null, cancellationToken);

            var empty = (await Assert.That((await Assert.That(controller.List()).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
            await Assert.That(empty.Items).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 构造带真实身份的管理面控制器
    /// </summary>
    /// <param name="services">宿主服务</param>
    /// <returns>管理面控制器</returns>
    private static PluginsController CreateController(IServiceProvider services)
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));
        return new PluginsController(
            services.GetRequiredService<IFurionPluginAdministration>(),
            services.GetRequiredService<IFurionManifestLocalizer>(),
            accessor);
    }

    /// <summary>
    /// 构造带图标的纯前端插件包
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <returns>插件包流</returns>
    private static MemoryStream FrontendPackage(string id)
    {
        var manifest = new FurionPluginManifest
        {
            Id = id,
            Name = id,
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", Icon = "assets/icon.svg" },
            Homepage = "https://example.com/" + id
        };
        return TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(manifest)),
            ("wwwroot/index.html", "<!DOCTYPE html><title>" + id + "</title>"),
            ("wwwroot/assets/icon.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"));
    }
}
