// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// OpenAPI 插件测试用的真实宿主启动器
/// </summary>
/// <remarks>
/// 启动真实宿主并监听随机端口，映射一个探测端点。
/// 插件启动与关闭超时均为 5 秒，缓存驱逐预算放宽到 120 秒，包信任策略为告警。
/// 配套用例见 <see cref="FurionOpenApiPluginTests" />。
/// </remarks>
internal static class FurionOpenApiPluginTestHost
{
    /// <summary>
    /// 文档插件标识
    /// </summary>
    public const string PluginId = "openapi-plugin";

    /// <summary>
    /// 启动带完整插件系统的真实宿主
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="applicationSurface">是否让文档插件文档化整个应用接口，默认假</param>
    /// <param name="explicitEndpointsApiExplorer">是否由宿主再显式登记一次原生端点接口描述，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 宿主</returns>
    public static async Task<WebApplication> StartHostAsync(string contentRoot, bool applicationSurface = false, bool explicitEndpointsApiExplorer = false, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, ApplicationName = "Furion.TestSupport", EnvironmentName = "Test" });
        builder.Logging.ClearProviders();
        if (applicationSurface)
        {
            builder.Configuration["Furion:Plugins:" + PluginId + ":ApiSurface"] = "application";
        }

        builder.AddFurion(options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(5);
            options.PluginHost.CacheEvictionBudget = TimeSpan.FromSeconds(120);
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
        });
        if (explicitEndpointsApiExplorer)
        {
            builder.Services.AddEndpointsApiExplorer();
        }

        var app = builder.Build();
        app.MapGet("/probe-host-endpoint", static () => "host-endpoint-ok");
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return app;
    }
}
