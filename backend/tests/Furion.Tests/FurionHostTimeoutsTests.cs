// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Hosting;

namespace Furion.Tests;

/// <summary>
/// 宿主端点超时边界测试
/// </summary>
/// <remarks>
/// 插件调用限时只约束插件端点，宿主自己的端点不受它影响。
/// </remarks>
public sealed class FurionHostTimeoutsTests
{
    /// <summary>
    /// 验证宿主长耗时端点不会被插件调用限时切断
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostEndpoint_LongRunning_NotAbortedByPluginInvocationTimeout(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = contentRoot,
            EnvironmentName = "Development"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion(options =>
        {
            options.Modules.LogOrderEnabled = false;
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            options.PluginCall.InvocationTimeout = TimeSpan.FromMilliseconds(200);
        });
        builder.Services.AddValidation();
        builder.Logging.ClearProviders();
        var app = builder.Build();
        await using var application = app;
        app.UseFurion();
        app.MapGet("slow-host-endpoint", async (CancellationToken requestAborted) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(700), requestAborted);
            return "slow-ok";
        });
        await app.StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        using var response = await client.GetAsync("slow-host-endpoint", cancellationToken);

        await Assert.That((int)response.StatusCode).IsEqualTo(200);
        await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("slow-ok");
    }
}
