// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Collections;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 零配置干净环境启动测试
/// </summary>
/// <remarks>
/// 内容根没有 appsettings、进程没有 <c>Furion__*</c> 环境变量。
/// 宿主仍须启动、提供健康端点、安装前端插件并在卸载后让路由消失。
/// </remarks>
public sealed class FurionZeroConfigStartupTests
{
    /// <summary>
    /// 验证干净环境下启动、安装、调用与卸载全流程
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CleanEnvironment_StartsAndServes(CancellationToken cancellationToken)
    {
        var previousEnvironment = SnapshotFurionEnvironment();
        var contentRoot = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        try
        {
            ClearFurionEnvironment();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
            builder.AddFurion(options =>
            {
                options.Modules.LogOrderEnabled = false;
                options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            });
            builder.Logging.ClearProviders();
            app = builder.Build();
            app.UseFurion();
            app.MapGet("/healthz", static () => "ok");
            app.Urls.Clear();
            app.Urls.Add("http://127.0.0.1:0");
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            var baseUrl = app.Urls.First();

            using var client = new HttpClient();
            var health = await client.GetStringAsync(baseUrl + "/healthz", cancellationToken);
            await Assert.That(health).IsEqualTo("ok");

            using var package = TestHelpers.Package(
                ("furion-plugin.json", """{"id":"zero-config","name":"Zero Config","version":"1.0.0","shape":"frontend","frontend":{"path":"wwwroot","entry":"index.html"}}"""),
                ("wwwroot/index.html", "zero-config-body"));
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await registry.InstallAsync(package, new FurionInstallOptions { AllowUnsigned = true, ActivateAfterInstall = true }, cancellationToken);

            var body = await GetWhenReadyAsync(client, baseUrl + "/furion/zero-config/", cancellationToken);
            await Assert.That(body).Contains("zero-config-body");

            await registry.UninstallAsync("zero-config", null, cancellationToken);
            await AssertGoneAsync(client, baseUrl + "/furion/zero-config/", cancellationToken);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: CancellationToken.None);
            }

            RestoreFurionEnvironment(previousEnvironment);
            TestHelpers.TryDeleteDirectory(contentRoot, wait: true);
        }
    }

    /// <summary>
    /// 轮询直到插件静态入口就绪，返回正文
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">入口地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>入口正文</returns>
    /// <exception cref="InvalidOperationException">限时内入口仍未就绪时抛出</exception>
    private static async Task<string> GetWhenReadyAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var response = await client.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                await Task.Delay(100, cancellationToken);
                continue;
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        throw new InvalidOperationException("The zero-config plugin entry did not become ready in time.");
    }

    /// <summary>
    /// 轮询直到插件路由消失
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">入口地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">限时内路由仍未消失时抛出</exception>
    private static async Task AssertGoneAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var response = await client.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return;
            }

            await Task.Delay(100, cancellationToken);
        }

        throw new InvalidOperationException("The zero-config plugin route did not disappear after uninstall.");
    }

    /// <summary>
    /// 记录当前进程的 <c>Furion__*</c> 环境变量
    /// </summary>
    /// <returns>环境变量快照</returns>
    private static Dictionary<string, string?> SnapshotFurionEnvironment()
    {
        var snapshot = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var name = (string)entry.Key;
            if (name.StartsWith("Furion__", StringComparison.OrdinalIgnoreCase))
            {
                snapshot[name] = (string?)entry.Value;
            }
        }

        return snapshot;
    }

    /// <summary>
    /// 清空当前进程的 <c>Furion__*</c> 环境变量
    /// </summary>
    private static void ClearFurionEnvironment()
    {
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var name = (string)entry.Key;
            if (name.StartsWith("Furion__", StringComparison.OrdinalIgnoreCase))
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }
    }

    /// <summary>
    /// 恢复启动前的 <c>Furion__*</c> 环境变量
    /// </summary>
    /// <param name="snapshot">环境变量快照</param>
    private static void RestoreFurionEnvironment(Dictionary<string, string?> snapshot)
    {
        ClearFurionEnvironment();
        foreach (var pair in snapshot)
        {
            Environment.SetEnvironmentVariable(pair.Key, pair.Value);
        }
    }
}
