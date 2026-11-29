// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 视图插件测试的真实宿主搭建帮手
/// </summary>
/// <remarks>
/// 启动带完整插件系统的真实 Web 宿主。
/// 解析宿主实际监听地址，把暂存目录打成插件包。
/// </remarks>
internal static class FurionViewsPluginTestHost
{
    /// <summary>
    /// 视图插件标识
    /// </summary>
    public const string PluginId = "views-plugin";

    /// <summary>
    /// 视图隔离对抗插件标识
    /// </summary>
    public const string Plugin2Id = "views-plugin2";

    /// <summary>
    /// 把测试输出下的视图插件暂存目录用真实打包器打成插件包
    /// </summary>
    /// <param name="includeXmlDocs">是否随包携带 XML 文档，默认 false</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    public static Task<MemoryStream> PackStagingAsync(bool includeXmlDocs = false, CancellationToken cancellationToken = default) => PackStagingAsync(PluginId, includeXmlDocs, cancellationToken: cancellationToken);

    /// <summary>
    /// 把测试输出下指定标识的视图插件暂存目录用真实打包器打成插件包
    /// </summary>
    /// <param name="stagingId">暂存目录插件标识</param>
    /// <param name="includeXmlDocs">是否随包携带 XML 文档，默认 false</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    /// <exception cref="ArgumentNullException">stagingId 为 null 时抛出</exception>
    /// <exception cref="ArgumentException">stagingId 为空或只含空白时抛出</exception>
    public static Task<MemoryStream> PackStagingAsync(string stagingId, bool includeXmlDocs = false, CancellationToken cancellationToken = default)
        => TestHelpers.PackStagingAsync(stagingId, includeXmlDocs, cancellationToken: cancellationToken);

    /// <summary>
    /// 捕获插件入口程序集所在装载上下文的弱引用
    /// </summary>
    /// <remarks>
    /// 程序集强引用只留在本方法内，调用方拿到的弱引用不会因本地变量存活而延长回收。
    /// </remarks>
    /// <param name="pluginHost">插件宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>装载上下文弱引用</returns>
    /// <exception cref="ArgumentNullException">pluginHost 为 null 时抛出</exception>
    /// <exception cref="ArgumentException">pluginId 为空或只含空白时抛出</exception>
    /// <exception cref="InvalidOperationException">插件入口程序集或装载上下文缺失时抛出</exception>
    public static WeakReference CaptureLoadContext(IFurionPluginHost pluginHost, string pluginId)
    {
        ArgumentNullException.ThrowIfNull(pluginHost);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var assembly = pluginHost.GetAssembly(pluginId)
            ?? throw new InvalidOperationException($"Plugin {pluginId} has no runtime assembly.");
        var context = AssemblyLoadContext.GetLoadContext(assembly)
            ?? throw new InvalidOperationException($"Plugin {pluginId} assembly has no load context.");
        return new WeakReference(context);
    }

    /// <summary>
    /// 获取宿主实际监听地址
    /// </summary>
    /// <param name="app">Web 宿主</param>
    /// <returns>实际监听地址</returns>
    public static string GetServerAddress(WebApplication app) =>
        app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault()
        ?? app.Urls.First();

    /// <summary>
    /// 启动带完整插件系统的真实宿主
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 宿主</returns>
    public static async Task<WebApplication> StartHostAsync(string contentRoot, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.AddFurion(options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
        });
        if (Environment.GetEnvironmentVariable("FURION_TEST_HOST_LOG") == "1")
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddSimpleConsole(options => options.SingleLine = false);
            builder.Logging.SetMinimumLevel(LogLevel.Information);
        }
        else
        {
            builder.Logging.ClearProviders();
        }
        var app = builder.Build();
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return app;
    }
}
