// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 校验插件之间的调用请求
/// </summary>
/// <remarks>
/// 插件互调请求用进程内密钥验签，端点只接受校验通过的请求。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionCoreServicesModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
internal sealed class FurionPluginCallModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.TryAddSingleton<FurionPluginEndpointClientFactory>();
        context.Services.TryAddSingleton(static serviceProvider => new FurionPluginCallNonceStore(
            new FurionRequestNonceStore(serviceProvider.GetService<TimeProvider>(), serviceProvider.GetService<FurionOptions>())));
    }

    /// <inheritdoc />
    /// <remarks>
    /// 端点客户端按调用方插件标识创建。
    /// </remarks>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var app = context.App;
        var dynamicServices = app.ApplicationServices.GetRequiredService<FurionDynamicServiceRegistry>();
        var clientFactory = app.ApplicationServices.GetRequiredService<FurionPluginEndpointClientFactory>();
        dynamicServices.Register(FurionDefaults.BrainId, new FurionPerConsumerRegistration(
            typeof(IFurionPluginEndpointClient),
            consumer => clientFactory.Create(consumer.ConsumerPluginId)));

        app.UseMiddleware<FurionPluginCallSignatureMiddleware>();
    }
}
