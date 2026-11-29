// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 让插件在请求里解析到框架运行期注册的服务
/// </summary>
/// <remarks>
/// 创建的服务实例随请求结束释放。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionRequestServicesModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var runtimeRegistry = app.ApplicationServices.GetRequiredService<FurionDynamicServiceRegistry>();
        app.Use(async (httpContext, inner) =>
        {
            var provider = new FurionRequestServiceProvider(httpContext.RequestServices, runtimeRegistry);
            httpContext.RequestServices = provider;
            httpContext.Response.RegisterForDisposeAsync(provider);
            await inner(httpContext);
        });
    }
}
