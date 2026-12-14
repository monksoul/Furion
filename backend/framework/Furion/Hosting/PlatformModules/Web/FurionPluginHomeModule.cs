// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件根地址中间件装到请求管道
/// </summary>
/// <remarks>
/// 清单声明的根地址落点在路由之前处理。
/// </remarks>
[FurionModule(Before = [typeof(FurionRoutingModule)])]
internal sealed class FurionPluginHomeModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseMiddleware<FurionPluginHomeMiddleware>();
    }
}
