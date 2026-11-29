// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件里的事件处理器订阅到事件总线
/// </summary>
/// <remarks>
/// 订阅在启动阶段异步完成，装配期不阻塞。
/// 插件卸载后自动取消订阅。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionStartupModule)])]
internal sealed class FurionEventHandlerModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddHostedService<FurionEventHandlerDeclarationHost>(static serviceProvider => new FurionEventHandlerDeclarationHost(
            () =>
            {
                var runtimeHost = serviceProvider.GetRequiredService<FurionPluginRuntimeHost>();
                var registry = serviceProvider.GetRequiredService<FurionDynamicServiceRegistry>();
                var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(FurionPluginDeclarationBinder));
                return FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(
                    serviceProvider,
                    serviceProvider.GetRequiredService<IFurionEventBus>(),
                    logger,
                    id => runtimeHost.TryGetResources(id, out var resources) ? resources : null,
                    registry.GetRootActivationView);
            },
            declaration => serviceProvider.GetRequiredService<FurionDiscoveryHub>().DeclareAsync(declaration),
            serviceProvider.GetRequiredService<ILoggerFactory>()));
    }
}
