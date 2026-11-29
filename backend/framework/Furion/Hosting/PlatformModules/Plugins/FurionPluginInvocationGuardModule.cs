// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 给插件端点加调用超时保护
/// </summary>
/// <remarks>
/// 声明式端点、最小 API 和 MVC 控制器动作都经过守卫。
/// 宿主和框架自己的端点不经过守卫。
/// </remarks>
[FurionModule(After = [typeof(FurionAuthenticationGateModule), typeof(FurionRoutingModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionPluginInvocationGuardModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseMiddleware<FurionPluginInvocationGuardMiddleware>();
    }
}
