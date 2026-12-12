// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 插件 HTTP 客户端工厂与卸载回收测试
/// </summary>
public sealed class FurionHttpClientPluginTests
{
    /// <summary>
    /// 测试插件标识
    /// </summary>
    private const string PluginId = "http-client-plugin";

    /// <summary>
    /// 验证插件通过工厂调用外部 HTTP 地址且卸载后回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Call_UsesHttpClientFactory_AndUninstallsWithoutResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await using var target = await StartTargetAsync(cancellationToken);
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient
            {
                BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app))
            };
            var targetUrl = $"{target.Urls.First()}/target";
            var url = $"/furion/{PluginId}/call?url={Uri.EscapeDataString(targetUrl)}";

            var response = await client.GetAsync(url, cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("http-client-ok");

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            await Assert.That(pluginHost.GetPlugin(PluginId)).IsNull().Because("The example plugin has no IFurionPlugin entry.");
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The HttpClient plugin load context must be collected after uninstall.");
            using var removed = await client.GetAsync($"/furion/{PluginId}/call", cancellationToken);
            await Assert.That(removed.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证只安装不调用时仍可卸载回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_WithoutCall_UninstallsWithoutResidue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await SignalRTestHost.StartWithPluginAsync(contentRoot, PluginId, cancellationToken: cancellationToken);
        try
        {
            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            await Assert.That(pluginHost.GetPlugin(PluginId)).IsNull().Because("The example plugin has no IFurionPlugin entry.");
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The HttpClient plugin load context must be collected after uninstall.");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 启动本地 HTTP 目标服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的目标服务</returns>
    private static async Task<WebApplication> StartTargetAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var target = builder.Build();
        target.MapGet("/target", static () => "http-client-ok");
        target.Urls.Add("http://127.0.0.1:0");
        await target.StartAsync(cancellationToken);
        return target;
    }
}
