// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 根槽插件控制器集成测试
/// </summary>
/// <remarks>
/// 清单里 mountAt 为 root 的控制器端点直接挂宿主根，不加插件前缀。
/// 端点仍归属插件，接入插件服务作用域与调用守门。
/// 移除插件部件后端点消失，宿主不留残留。
/// </remarks>
public sealed class FurionRootControllersIntegrationTests
{
    /// <summary>
    /// 验证根控制器端点挂宿主根、归属插件，移除部件后消失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootController_ServesAtHostRoot_AndRemoves(CancellationToken cancellationToken)
    {
        var (app, baseUrl) = await StartAppAsync(cancellationToken);
        var directory = TestHelpers.CreateTempDirectory();
        AssemblyLoadContext? loadContext = null;
        Assembly? assembly = null;
        try
        {
            (assembly, loadContext) = InstallRootPlugin(app, directory);

            using var client = new HttpClient();
            await Assert.That(await TestWait.ForSuccessAsync(client, baseUrl + "/root-ping", cancellationToken: cancellationToken)).IsEqualTo("root-ok");
            await Assert.That((await client.GetAsync(baseUrl + "/root-secure", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

            var descriptors = GetDescriptors(app)
                .Where(static descriptor => descriptor.ControllerName == "Root")
                .ToList();
            var ping = descriptors.Single(static descriptor => descriptor.ActionName == "Ping");
            await Assert.That(ping.AttributeRouteInfo!.Template).IsEqualTo("root-ping");
            await Assert.That(descriptors).All(descriptor => descriptor.EndpointMetadata.OfType<FurionPluginEndpointMetadata>().Single().PluginId == "root-token");

            FurionApplicationParts.Remove(app.Services, assembly);

            await Assert.That((await client.GetAsync(baseUrl + "/root-ping", cancellationToken)).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            loadContext?.Unload();
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 启动仅经 AddFurion 与 UseFurion 装配的真实宿主
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用与基地址</returns>
    private static async Task<(WebApplication App, string BaseUrl)> StartAppAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion(options => options.PluginHost.DeveloperScanEnabled = false);
        var app = builder.Build();
        app.UseFurion();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return (app, app.Urls.First());
    }

    /// <summary>
    /// 编译并在独立插件装载上下文中装载根控制器插件
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <param name="directory">插件安装目录</param>
    /// <returns>插件程序集与其装载上下文</returns>
    private static (Assembly Assembly, AssemblyLoadContext LoadContext) InstallRootPlugin(WebApplication app, string directory)
    {
        Directory.CreateDirectory(Path.Combine(directory, "snippets"));
        File.WriteAllText(Path.Combine(directory, "snippets", "RootController.cs"), """
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Furion.Mvc;

namespace RootTokenPlugin;

[FurionController]
[AllowAnonymous]
public sealed class RootController
{
    [HttpGet("/root-ping")]
    public string Ping() => "root-ok";
}

[FurionController]
[Authorize]
public sealed class SecureRootController
{
    [HttpGet("/root-secure")]
    public string Ping() => "secure-ok";
}
""");
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"), true);
        var entry = FurionTestPluginCompiler.Compile(directory, "root-token", ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, entry);
        var context = new FurionPluginLoadContext("root-token", assemblyPath, FurionPluginMountSlot.Root);
        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        FurionApplicationParts.Add(app.Services, assembly);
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
