// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件中间件锚点装到请求管道
/// </summary>
/// <remarks>
/// 插件注册的中间件都插在锚点上。
/// 锚点在授权之后，插件中间件只处理已通过授权的请求。
/// </remarks>
[FurionModule(After = [typeof(FurionStartupConfigureModule)])]
internal sealed class FurionPluginPipelineAnchorModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseMiddleware<FurionPluginExceptionBoundaryMiddleware>();
        context.App.UseMiddleware<FurionPluginScopedLocationMiddleware>();
        context.App.UseMiddleware<FurionPluginPipelineAnchorMiddleware>();
    }
}
