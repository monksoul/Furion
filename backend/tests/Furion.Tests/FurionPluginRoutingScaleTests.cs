// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件端点路由规模测试
/// </summary>
/// <remarks>
/// 在真实宿主上登记一千个插件端点，验证路由表按插件前缀命中正确端点。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionPluginRoutingScaleTests
{
    /// <summary>
    /// 验证一千个插件端点的真实路由正确且耗时有界
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task RealHost_ThousandPluginEndpoints_RouteToCorrectPluginWithinBudget(CancellationToken cancellationToken)
    {
        var (app, pluginIds) = await PluginScaleHost.BootAsync(1_000, "/route", interopOnly: false, cancellationToken);
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(30) };
            var stopwatch = Stopwatch.StartNew();
            for (var index = 0; index < pluginIds.Length; index += 5)
            {
                var response = await client.GetStringAsync("/furion/" + pluginIds[index] + "/route", cancellationToken);
                await Assert.That(response).IsEqualTo("/furion/" + pluginIds[index] + "/route|none");
            }

            stopwatch.Stop();
            await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(30))
                .Because($"routing 200 requests across 1,000 plugin endpoints took {stopwatch.Elapsed.TotalSeconds:F1}s");
        }
        finally
        {
            await app.StopBoundedAsync();
            await app.DisposeAsync();
        }
    }
}
