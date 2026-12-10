// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.AspNetCore.Hosting;

namespace Furion.Tests;

/// <summary>
/// 带真实监听地址的插件测试宿主
/// </summary>
/// <remarks>
/// 按真实产品装配大脑并开启原生监听，供插件静态资源与端点的 HTTP 断言使用。
/// 释放时停止宿主并删除内容根目录。
/// </remarks>
internal sealed class PluginHttpTestHost : IAsyncDisposable
{
    /// <summary>
    /// 初始化测试宿主
    /// </summary>
    /// <param name="app">已启动的 Web 应用</param>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="registry">插件注册中心</param>
    private PluginHttpTestHost(WebApplication app, HttpClient client, string contentRoot, IFurionPluginRegistry registry)
    {
        App = app;
        Client = client;
        ContentRoot = contentRoot;
        Registry = registry;
    }

    /// <summary>
    /// 已启动的 Web 应用
    /// </summary>
    public WebApplication App { get; }

    /// <summary>
    /// HTTP 客户端
    /// </summary>
    public HttpClient Client { get; }

    /// <summary>
    /// 内容根目录
    /// </summary>
    public string ContentRoot { get; }

    /// <summary>
    /// 插件注册中心
    /// </summary>
    public IFurionPluginRegistry Registry { get; }

    /// <summary>
    /// 启动测试宿主
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="configure">额外的选项配置，默认空</param>
    /// <param name="configureLogging">额外的日志配置，默认空</param>
    /// <returns>已启动的宿主</returns>
    public static async Task<PluginHttpTestHost> StartAsync(CancellationToken cancellationToken, Action<FurionOptions>? configure = null, Action<ILoggingBuilder>? configureLogging = null)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion(options =>
        {
            options.Modules.LogOrder = false;
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            configure?.Invoke(options);
        });
        builder.Services.AddValidation();
        builder.Logging.ClearProviders();
        configureLogging?.Invoke(builder.Logging);
        var app = builder.Build();
        app.UseFurion();
        await app.StartAsync(cancellationToken);
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        return new PluginHttpTestHost(app, client, contentRoot, app.Services.GetRequiredService<IFurionPluginRegistry>());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
        TestHelpers.TryDeleteDirectory(ContentRoot);
    }
}
