// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 检查带控制器插件卸载后可回收 ALC 立即释放且存活插件仍可路由
/// </summary>
/// <remarks>
/// ALC 指程序集加载上下文，是 .NET 装载程序集并支持整体卸载的容器。
/// 卸载后即使没有后续请求，ALC 也必须在限时内回收，否则算残留。
/// 回收后同一宿主的其他插件仍要能被路由命中。
/// 用例等待回收最多 30 秒，超时即失败。
/// </remarks>
public sealed class FurionControllerPluginAlcResidueTests
{
    /// <summary>
    /// 验证卸载带控制器插件后装载上下文立即回收、端点移除且存活插件仍可路由
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ControllerPlugin_UninstallsAlcImmediately_RemovesEndpointsAndKeepsSurvivors(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionViewsPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();

            await using var packageFirst = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.PluginId, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(packageFirst, cancellationToken)).IsTrue();
            await using var packageSecond = await FurionViewsPluginTestHost.PackStagingAsync(FurionViewsPluginTestHost.Plugin2Id, cancellationToken: cancellationToken);
            await Assert.That(await registry.TryInstallBundledAsync(packageSecond, cancellationToken)).IsTrue();

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };

            await TestWait.ForSuccessAsync(client, "/furion/views-plugin/index", cancellationToken: cancellationToken);
            await TestWait.ForSuccessAsync(client, "/furion/views-plugin2/index", cancellationToken: cancellationToken);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, FurionViewsPluginTestHost.PluginId);

            await registry.UninstallAsync(FurionViewsPluginTestHost.PluginId, null, cancellationToken);

            await TestHelpers.WaitForUnloadAsync(loadContext, TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The controller plugin load context must be collected immediately after uninstall without any subsequent request.");

            var survivor = await TestWait.ForSuccessAsync(client, "/furion/views-plugin2/index", cancellationToken: cancellationToken);
            await Assert.That(survivor).Contains("Views Plugin Two");

            using var removed = await client.GetAsync("/furion/views-plugin/index", cancellationToken);
            await Assert.That(removed.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
