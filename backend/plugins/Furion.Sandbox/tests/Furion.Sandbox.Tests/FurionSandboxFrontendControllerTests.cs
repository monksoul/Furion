// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using System.Text.Json;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 管理控制台引导载荷控制器测试
/// </summary>
/// <remarks>
/// 载荷只包含普通插件槽且声明前端的运行中插件。
/// 管理槽插件与无前端插件不进入载荷。
/// </remarks>
public sealed class FurionSandboxFrontendControllerTests
{
    /// <summary>
    /// 验证引导载荷要求 Furion 策略认证且不允许匿名访问
    /// </summary>
    [Test]
    public async Task FrontendController_RequiresFurionPolicy()
    {
        var controller = typeof(FrontendController);

        await Assert.That(controller.GetCustomAttribute<AllowAnonymousAttribute>()).IsNull();
        var authorize = (await Assert.That(controller.GetCustomAttribute<AuthorizeAttribute>()).IsTypeOf<AuthorizeAttribute>())!;
        await Assert.That(authorize.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
    }

    /// <summary>
    /// 验证引导载荷要求 <c>plugins.view</c> 权限
    /// </summary>
    /// <remarks>
    /// 载荷暴露插件标识与前端资源前缀，仅认证不足以读取。
    /// </remarks>
    [Test]
    public async Task FrontendController_RequiresViewPluginsPermission()
    {
        var permission = typeof(FrontendController).GetCustomAttribute<FurionPermissionAttribute>();

        await Assert.That(permission).IsNotNull();
        await Assert.That(permission!.Permission).IsEqualTo(FurionSandboxPermissions.ViewPlugins);
    }

    /// <summary>
    /// 验证只返回普通插件槽的前端注册并拼出资源基地址
    /// </summary>
    [Test]
    public async Task Get_FiltersAdminAndFrontendlessPlugins()
    {
        var demoManifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "Demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Description = "demo frontend",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/hello", Anonymous = true }],
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.js", BasePath = "app" }
        };
        var adminManifest = new FurionPluginManifest
        {
            Id = "admin-tools",
            Name = "Admin",
            Version = "1.0.0",
            Entry = "admin.dll",
            MountAt = FurionPluginMountSlot.Admin,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.js" }
        };
        var controller = new FrontendController(new StubPluginAdministration
        {
            RunningRecords =
            [
                Record("demo", demoManifest),
                Record("admin-tools", adminManifest),
                Record("plain", new FurionPluginManifest { Id = "plain", Name = "Plain", Version = "1.0.0", Entry = "plain.dll" })
            ],
            InstalledIds = ["demo", "admin-tools", "plain"]
        }, new FurionOptions());

        var body = (await Assert.That((await Assert.That(controller.Get()).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxFrontendBootstrap>())!;

        var plugin = (await Assert.That(body.Plugins).HasSingleItem())!;
        await Assert.That(plugin.PluginId).IsEqualTo("demo");
        await Assert.That(plugin.AssetsBase).IsEqualTo("/furion/demo/app");
        await Assert.That(plugin.Frontend.Entry).IsEqualTo("index.js");

        var json = JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await Assert.That(json).DoesNotContain("\"endpoints\"");
    }

    /// <summary>
    /// 构造运行中插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="manifest">插件清单</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord Record(string pluginId, FurionPluginManifest manifest) => new()
    {
        PluginId = pluginId,
        Manifest = manifest,
        State = FurionPluginState.Enabled,
        InstallPath = "/opt/plugins/" + pluginId,
        InstalledAtUtc = DateTimeOffset.UnixEpoch
    };
}
