// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件端点和 MVC 端点接入路由
/// </summary>
/// <remarks>
/// 打开端点接口描述，重复登记不会产生重复项。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionStartupModule)])]
internal sealed class FurionEndpointDataSourcesModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.TryAddSingleton<FurionPluginEndpointDataSource>();
        context.Services.TryAddEnumerable(ServiceDescriptor.Transient<IApiDescriptionProvider, FurionDeclarativeEndpointDescriptionProvider>());
        context.Services.TryAddSingleton<FurionProviderLoginRegistry>();
        context.Services.TryAddEnumerable(ServiceDescriptor.Transient<IApiDescriptionProvider, FurionProviderLoginDescriptionProvider>());
        context.Services.AddEndpointsApiExplorer();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var pluginDataSources = app.ApplicationServices.GetRequiredService<FurionPluginEndpointDataSource>();
        pluginDataSources.AttachHostDataSources(app.DataSources);
        app.DataSources.Add(pluginDataSources);
        context.App.MapControllers();
        context.App.MapRazorPages();
    }
}
