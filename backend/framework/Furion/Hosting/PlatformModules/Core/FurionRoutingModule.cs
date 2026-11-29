// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 启用请求路由匹配与请求超时
/// </summary>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionRoutingModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddRequestTimeouts();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseRouting();
        context.App.UseRequestTimeouts();
        context.App.UseMiddleware<FurionPluginTimeoutExemptionMiddleware>();
    }
}
