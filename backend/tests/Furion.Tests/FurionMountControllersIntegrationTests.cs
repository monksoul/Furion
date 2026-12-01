// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 按装载上下文挂载槽位的控制器集成测试
/// </summary>
/// <remarks>
/// 管理槽控制器挂到管理前缀，路径里不带插件标识。
/// 根槽控制器挂宿主根。
/// 从应用部件里移除控制器所在程序集后路由立即消失。
/// </remarks>
public sealed class FurionMountControllersIntegrationTests
{
    /// <summary>
    /// 验证管理槽与根槽端点路径正确且移除部件后消失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MountedControllers_ServeBySlot_AndRemove(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        var directory = TestHelpers.CreateTempDirectory();
        AssemblyLoadContext? adminContext = null;
        AssemblyLoadContext? rootContext = null;
        Assembly? adminAssembly = null;
        Assembly? rootAssembly = null;
        try
        {
            (adminAssembly, adminContext) = InstallPlugin(directory, "admin-console", "AdminMountController.cs", FurionPluginMountSlot.Admin);
            (rootAssembly, rootContext) = InstallPlugin(directory, "root-app", "RootMountController.cs", FurionPluginMountSlot.Root);
            FurionApplicationParts.Add(app.Services, adminAssembly);
            FurionApplicationParts.Add(app.Services, rootAssembly);

            using var client = new HttpClient();
            await Assert.That(await TestWait.ForSuccessAsync(client, baseUrl + "/furion/furion-mount-ping", cancellationToken: cancellationToken)).IsEqualTo("admin-mount-ok");
            await Assert.That(await TestWait.ForSuccessAsync(client, baseUrl + "/root-mount-ping", cancellationToken: cancellationToken)).IsEqualTo("root-mount-ok");

            var descriptors = GetDescriptors(app);
            var admin = descriptors.Single(static descriptor => descriptor.ControllerName == "AdminMount");
            await Assert.That(admin.AttributeRouteInfo!.Template).IsEqualTo("furion/furion-mount-ping");
            await Assert.That(admin.AttributeRouteInfo.Template).DoesNotContain("admin-console");
            var root = descriptors.Single(static descriptor => descriptor.ControllerName == "RootMount");
            await Assert.That(root.AttributeRouteInfo!.Template).IsEqualTo("root-mount-ping");

            FurionApplicationParts.Remove(app.Services, adminAssembly);
            FurionApplicationParts.Remove(app.Services, rootAssembly);

            await Assert.That((await client.GetAsync(baseUrl + "/furion/furion-mount-ping", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            await Assert.That((await client.GetAsync(baseUrl + "/root-mount-ping", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            adminContext?.Unload();
            rootContext?.Unload();
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 启动测试宿主
    /// </summary>
    /// <remarks>
    /// 宿主只经 <c>AddFurion</c> 与 <c>UseFurion</c> 装配。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用与基地址</returns>
    private static async Task<(WebApplication App, string BaseUrl)> StartAppAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion();
        var app = builder.Build();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return (app, app.Urls.First());
    }

    /// <summary>
    /// 写入插件源码并在指定挂载槽位的装载上下文中装载
    /// </summary>
    /// <param name="root">插件根目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="fileName">源码文件名</param>
    /// <param name="mount">端点挂载槽位</param>
    /// <returns>插件程序集与其装载上下文</returns>
    private static (Assembly Assembly, AssemblyLoadContext LoadContext) InstallPlugin(string root, string pluginId, string fileName, FurionPluginMountSlot mount)
    {
        var directory = Path.Combine(root, pluginId);
        Directory.CreateDirectory(Path.Combine(directory, "snippets"));
        var source = fileName switch
        {
            "AdminMountController.cs" => """
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace AdminMountPlugin;

[FurionController]
[AllowAnonymous]
public sealed class AdminMountController
{
    [HttpGet("/furion-mount-ping")]
    public string Ping() => "admin-mount-ok";
}
""",
            _ => """
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace RootMountPlugin;

[FurionController]
[AllowAnonymous]
public sealed class RootMountController
{
    [HttpGet("/root-mount-ping")]
    public string Ping() => "root-mount-ok";
}
"""
        };
        File.WriteAllText(Path.Combine(directory, "snippets", fileName), source);
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
        var entry = FurionTestPluginCompiler.Compile(directory, pluginId, ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, entry);
        var context = new FurionPluginLoadContext(pluginId, assemblyPath, mount);
        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        return (assembly, context);
    }

    /// <summary>
    /// 读取控制器操作描述集合
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <returns>控制器操作描述集合</returns>
    private static List<ControllerActionDescriptor> GetDescriptors(WebApplication app) =>
        [.. app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>()];
}
