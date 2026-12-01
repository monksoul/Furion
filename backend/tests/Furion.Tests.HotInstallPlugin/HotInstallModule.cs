// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 热安装演示模块
/// </summary>
/// <remarks>
/// 构建期注册标记服务、后台服务与 SignalR，运行期加响应头并映射端点。
/// 模块随插件安装与卸载一起生效或移除。
/// </remarks>
public sealed class HotInstallModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<HotService>();
        context.Services.AddHostedService<HotBackground>();
        context.Services.AddSignalR();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.Use(async (HttpContext httpContext, RequestDelegate next) =>
        {
            httpContext.Response.Headers["X-Hot"] = "1";
            await next(httpContext);
        });

        context.App.MapGet("info", (HotService service) => service.Id);
        context.App.MapGet("background", () => HotBackground.Ran ? "ran" : "not-yet");
        context.App.MapHub<HotHub>("/hub");
    }
}
