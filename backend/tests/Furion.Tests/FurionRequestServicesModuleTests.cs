// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 请求服务提供器替换范围的测试
/// </summary>
/// <remarks>
/// 只有插件端点与插件前缀请求替换请求服务提供器，宿主请求保持原生语义。
/// </remarks>
public sealed class FurionRequestServicesModuleTests
{
    /// <summary>
    /// 验证宿主请求不被替换请求服务提供器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostRequest_KeepsNativeEnumerableSemantics(CancellationToken cancellationToken)
    {
        using var app = TestHelpers.CreateApp(configureServices: static services =>
        {
            services.AddSingleton<RequestServicesProbe>();
            services.AddSingleton<RequestServicesProbe>();
        });
        app.App.MapGet("/native-request-services", static (HttpContext context) =>
        {
            var count = context.RequestServices.GetServices<RequestServicesProbe>().Count();
            return context.RequestServices.GetType().FullName + "|" + count;
        });
        app.App.MapGet("/furion/demo-probe/middleware-probe", static (HttpContext context) =>
            context.RequestServices.GetType().FullName ?? "unknown");
        var table = app.App.Services.GetRequiredService<FurionPluginPipelineTable>();
        table.Set("demo-probe", FurionPluginMountSlot.Plugin, FurionDefaults.RoutePrefix, []);
        await app.StartAsync(cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.App.Urls.First();

        var hostResponse = await client.GetStringAsync(url + "/native-request-services", cancellationToken);
        var pluginResponse = await client.GetStringAsync(url + "/furion/demo-probe/middleware-probe", cancellationToken);

        await Assert.That(hostResponse).DoesNotContain(typeof(FurionRequestServiceProvider).FullName!)
            .Because("a host request must keep the native RequestServices provider.");
        await Assert.That(hostResponse).Contains("2");
        await Assert.That(pluginResponse).IsEqualTo(typeof(FurionPluginServiceScope).FullName!)
            .Because("a request under a plugin prefix must expose a plugin-aware provider instead of the native host provider.");
    }

    /// <summary>
    /// 请求服务枚举探针
    /// </summary>
    private sealed class RequestServicesProbe;
}
