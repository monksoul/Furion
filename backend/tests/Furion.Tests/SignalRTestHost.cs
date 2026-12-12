// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// SignalR 集成测试的宿主装配入口
/// </summary>
/// <remarks>
/// 测试宿主把 <c>Furion:Security:AllowEphemeralKeys</c> 设为真。
/// 插件启动、停止与卸载上限分别为 10 秒、5 秒、3 秒，包信任策略为警告。
/// </remarks>
internal static class SignalRTestHost
{
    /// <summary>
    /// 启动 SignalR 集成测试宿主
    /// </summary>
    /// <param name="contentRoot">宿主内容根目录</param>
    /// <param name="configureHost">宿主原生服务配置回调，空时不追加</param>
    /// <param name="invocationTimeout">插件终端调用限时，空时不覆盖</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 应用</returns>
    internal static async Task<WebApplication> StartAsync(
        string contentRoot,
        Action<WebApplicationBuilder>? configureHost = null,
        TimeSpan? invocationTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.Logging.ClearProviders();
        builder.Configuration["Furion:Security:AllowEphemeralKeys"] = "true";
        builder.AddFurion(options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(10);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(3);
            options.PluginHost.UnloadPollInterval = TimeSpan.FromMilliseconds(200);
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            if (invocationTimeout is { } timeout)
            {
                options.PluginCall.InvocationTimeout = timeout;
            }
        });
        configureHost?.Invoke(builder);

        var app = builder.Build();
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return app;
    }

    /// <summary>
    /// 启动宿主并安装已启用的探针插件
    /// </summary>
    /// <param name="contentRoot">宿主内容根目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="configureHost">宿主原生服务配置回调，空时不追加</param>
    /// <param name="invocationTimeout">插件终端调用限时，空时不覆盖</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动并装好插件的 Web 应用</returns>
    internal static async Task<WebApplication> StartWithPluginAsync(
        string contentRoot,
        string pluginId,
        Action<WebApplicationBuilder>? configureHost = null,
        TimeSpan? invocationTimeout = null,
        CancellationToken cancellationToken = default)
    {
        var app = await StartAsync(contentRoot, configureHost, invocationTimeout, cancellationToken);
        try
        {
            await InstallPluginAsync(app.Services, pluginId, cancellationToken);
            return app;
        }
        catch
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// 安装探针插件并确认已启用
    /// </summary>
    /// <param name="services">宿主服务提供器</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static async Task InstallPluginAsync(IServiceProvider services, string pluginId, CancellationToken cancellationToken)
    {
        var registry = services.GetRequiredService<IFurionPluginRegistry>();
        await using var package = await TestHelpers.PackStagingAsync(pluginId, cancellationToken: cancellationToken);
        await Assert.That(await registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
        var record = registry.Find(pluginId);
        await Assert.That(record is { State: FurionPluginState.Enabled }).IsTrue();
    }
}
