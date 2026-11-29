// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 跨插件同名路由的隔离测试
/// </summary>
/// <remarks>
/// 路由名是进程级命名空间。
/// 两个插件都写 Name = "Probe" 且模板不同时，内核必须按插件把名字改写成插件内唯一的名字，否则 MVC 构建路由时直接失败，宿主全部端点不可用。
/// 改写后链接生成仍按插件内部写法的短名字解析到本插件自己的路由。
/// </remarks>
public sealed class FurionControllerRouteIsolationTests
{
    /// <summary>
    /// 两个插件用同一个路由名时两端点都能服务，且各自解析回自己的路径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TwoPlugins_SameRouteName_DifferentTemplates_BothEndpointsServe(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        var loadContexts = new List<AssemblyLoadContext>();
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
            builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
            builder.AddFurion();
            app = builder.Build();
            app.UseFurion();

            foreach (var pluginId in new[] { "route-a", "route-b" })
            {
                var installPath = Path.Combine(directory, pluginId);
                Directory.CreateDirectory(installPath);
                var snippets = Path.Combine(installPath, "snippets");
                Directory.CreateDirectory(snippets);
                await File.WriteAllTextAsync(Path.Combine(snippets, "ProbeController.cs"), ProbeControllerSource, cancellationToken);
                File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(installPath, "Furion.Abstractions.dll"), true);
                var entry = FurionTestPluginCompiler.Compile(installPath, pluginId, ["snippets/**"]);
                var context = new FurionPluginLoadContext(pluginId, Path.Combine(installPath, entry));
                loadContexts.Add(context);
                FurionApplicationParts.Add(app.Services, context.LoadFromAssemblyPath(Path.Combine(installPath, entry)));
            }

            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = new HttpClient();
            var baseUrl = app.Urls.First();

            foreach (var pluginId in new[] { "route-a", "route-b" })
            {
                var expected = "/furion/" + pluginId + "/probe";
                using var response = await client.GetAsync(baseUrl + expected, cancellationToken);
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo(expected);
            }
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            foreach (var context in loadContexts)
            {
                context.Unload();
            }

            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 插件内只写短路由名，返回自己路径的动作源码
    /// </summary>
    private const string ProbeControllerSource = """
using Microsoft.AspNetCore.Mvc;

namespace RouteIsolationPlugin;

/// <summary>
/// 只声明一个命名路由的控制器
/// </summary>
public sealed class ProbeController : Controller
{
    /// <summary>
    /// 返回本插件命名路由解析出的路径
    /// </summary>
    /// <returns>路由路径文本</returns>
    [HttpGet("probe", Name = "Probe")]
    public IActionResult Index() => Content(Url.RouteUrl("Probe") ?? "null", "text/plain");
}
""";
}
