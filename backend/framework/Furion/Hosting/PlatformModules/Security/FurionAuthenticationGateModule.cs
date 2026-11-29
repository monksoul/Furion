// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 执行插件端点授权
/// </summary>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionPluginCallModule), typeof(FurionCoreServicesModule), typeof(FurionAuthenticationModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionAuthenticationGateModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseAuthorization();
    }
}
