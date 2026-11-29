// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 样板插件模块
/// </summary>
/// <remarks>
/// 注册心跳后台服务、SignalR hub、演示中间件和最小端点。
/// </remarks>
public sealed class DemoModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddHostedService<HeartbeatBackgroundTask>();
        context.Services.AddSingleton<DemoHubBroadcaster>();
        context.Services.AddSignalR();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.Use(static async (httpContext, next) =>
        {
            httpContext.Response.Headers["X-Demo"] = "1";
            await next(httpContext);
        });

        context.App.MapGet("ping", static () => "pong");
        context.App.MapHub<DemoHub>("/hub");
    }
}
