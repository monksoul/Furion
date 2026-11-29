// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime.ExternalProcess;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 注册插件健康检查与后台巡检
/// </summary>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionStartupModule)])]
internal sealed class FurionHealthModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var services = context.Services;

        services.TryAddSingleton(static serviceProvider => new FurionPluginHealthCheckRegistry(
            serviceProvider.GetService<ILogger<FurionPluginHealthCheckRegistry>>(),
            serviceProvider.GetRequiredService<FurionOptions>(),
            serviceProvider.GetService<TimeProvider>()));
        services.TryAddSingleton(static serviceProvider => new FurionPluginHealthCheckExecutor(
            serviceProvider.GetRequiredService<IFurionPluginRegistry>(),
            serviceProvider.GetRequiredService<FurionPluginHealthCheckRegistry>(),
            serviceProvider.GetRequiredService<FurionOptions>(),
            serviceProvider.GetService<TimeProvider>(),
            serviceProvider.GetService<ILogger<FurionPluginHealthCheckExecutor>>(),
            serviceProvider.GetService<FurionExternalProcessHost>(),
            serviceProvider.GetService<IFurionWatchdogMonitorStore>()));
        services.TryAddSingleton<FurionPluginHealthQuery>();
        services.TryAddSingleton<FurionPluginsHealthCheck>();

        services.AddHealthChecks().AddCheck<FurionPluginsHealthCheck>(FurionPluginsHealthCheck.RegistrationName, HealthStatus.Unhealthy, [FurionPluginsHealthCheck.Tag]);

        services.AddHostedService<FurionPluginHealthMonitorWorker>();
    }
}
