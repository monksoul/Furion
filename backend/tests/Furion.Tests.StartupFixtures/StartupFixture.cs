// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Tests.StartupFixtures;

/// <summary>
/// 启动阶段激活的测试模块
/// </summary>
/// <remarks>
/// 注册一个返回插件标识的单例，并映射一个探测端点。
/// 中间件在响应开始时写入 <c>X-Startup-Configured</c> 响应头。
/// </remarks>
public sealed class StartupFixtureModule : IFurionModule
{
    /// <summary>
    /// 中间件标记响应头名
    /// </summary>
    public const string ConfiguredHeaderName = "X-Startup-Configured";

    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton(() => context.PluginEnvironment?.PluginId ?? "fixture");
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.Use(static next => async httpContext =>
        {
            httpContext.Response.OnStarting(() =>
            {
                httpContext.Response.Headers[ConfiguredHeaderName] = "true";
                return Task.CompletedTask;
            });
            await next(httpContext);
        });
        context.App.MapGet("probe", (Func<string> providePluginId) => providePluginId()).AllowAnonymous();
    }
}

/// <summary>
/// 启动阶段激活的测试插件入口
/// </summary>
/// <remarks>
/// 启动与停止都不做任何事。
/// 端点、中间件与服务注册在同项目的模块里。
/// </remarks>
public sealed class StartupFixturePlugin : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
