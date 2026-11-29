// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 启用进程型插件的请求转发
/// </summary>
[FurionModule(After = [typeof(FurionStartupModule), typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionStartupConfigureModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseMiddleware<FurionExternalProcessProxyMiddleware>();
    }
}
