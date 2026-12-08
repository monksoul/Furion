// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Hosting;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 插件路由规模用例的宿主构造器
/// </summary>
/// <remarks>
/// 在真实 WebApplication 上登记指定数量的插件端点并启动监听。
/// </remarks>
internal static class PluginScaleHost
{
    /// <summary>
    /// 启动带指定数量插件端点的真实宿主
    /// </summary>
    /// <param name="pluginCount">插件数量</param>
    /// <param name="path">每个插件的端点路径</param>
    /// <param name="interopOnly">是否只允许插件互调</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的应用与插件标识清单</returns>
    internal static async Task<(WebApplication App, string[] PluginIds)> BootAsync(int pluginCount, string path, bool interopOnly,
        CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = TestHelpers.CreateTempDirectory(),
            EnvironmentName = "Test"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion();
        var app = builder.Build();
        app.UseFurion();

        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        var pluginIds = new string[pluginCount];
        for (var index = 0; index < pluginCount; index++)
        {
            var pluginId = "scale-" + index.ToString("D4", CultureInfo.InvariantCulture);
            pluginIds[index] = pluginId;
            var declaration = new FurionPluginEndpoint
            {
                Method = "GET",
                Path = path,
                Handler = "PluginScaleFixture:PathAndCaller",
                Anonymous = !interopOnly,
                InteropOnly = interopOnly
            };
            source.Add(FurionDeclarativeEndpointFactory.Create(
                pluginId, declaration, typeof(PluginScaleFixture).Assembly, app.Services));
        }

        await app.StartBoundedAsync(cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
        return (app, pluginIds);
    }
}
