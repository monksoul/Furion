// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Development;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 注册启动期的后台服务
/// </summary>
[FurionModule(After = [typeof(FurionCoreServicesModule), typeof(FurionControllersSetupModule)])]
internal sealed class FurionStartupModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;
        services.TryAddSingleton<FurionStartupBannerState>();
        services.TryAddSingleton<FurionStartupNoticeCollector>();
        services.AddHostedService<FurionDeveloperPluginResolutionHost>();
        services.AddHostedService<FurionPluginStartupHost>();
        services.AddHostedService<FurionRootRouteConflictHostedService>();
        services.AddHostedService<FurionPluginAuthorizationAuditHost>();
        services.AddHostedService<FurionPendingCleanupSweeper>();
    }
}
