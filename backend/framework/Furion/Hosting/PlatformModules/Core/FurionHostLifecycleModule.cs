// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 注册启动横幅、受管重启就绪与授权策略校验
/// </summary>
[FurionModule(After = [typeof(FurionBundledPluginsModule)])]
internal sealed class FurionHostLifecycleModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddHostedService<FurionStartupBannerHost>();
        context.Services.AddHostedService<FurionRestartReadinessHost>();
        context.Services.AddHostedService<FurionControllerAuthorizationPolicyValidationHost>();
    }
}
