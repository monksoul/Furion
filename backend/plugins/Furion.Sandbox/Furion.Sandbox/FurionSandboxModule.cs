// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Modules;
using Furion.Plugins.Scope;
using Furion.Sandbox.HostMonitoring;
using Furion.Sandbox.Security;
using Furion.Sandbox.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox;

/// <summary>
/// 管理控制台插件模块
/// </summary>
/// <remarks>
/// 登记管理操作审计存储，审计写在宿主数据目录，卸载插件不删除。
/// 登记应用设置存储并订阅插件卸载，卸载后摘掉对应菜单条目。
/// </remarks>
public sealed class FurionSandboxModule : IFurionModule
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">模块构建上下文为空时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.TryAddSingleton(provider =>
        {
            var pluginDataPath = provider.GetRequiredService<IFurionPluginEnvironment>().DataPath;
            var auditDirectory = Path.Combine(Path.GetDirectoryName(pluginDataPath) ?? pluginDataPath, "management-audit");
            return new FurionSandboxAuditStore(auditDirectory, provider.GetService<ILogger<FurionSandboxAuditStore>>());
        });
        context.Services.TryAddSingleton(provider =>
        {
            var environment = provider.GetRequiredService<IFurionPluginEnvironment>();
            var store = new FurionSandboxAppSettingsStore(environment.DataPath, provider.GetService<ILogger<FurionSandboxAppSettingsStore>>());
            _ = store.SubscribeUninstall(provider.GetRequiredService<IFurionEventBus>(), environment.PluginId);
            return store;
        });
        AddHostMonitoring(context.Services);
    }

    /// <summary>
    /// 登记宿主监控服务与采样后台服务
    /// </summary>
    /// <param name="services">服务集合</param>
    internal static void AddHostMonitoring(IServiceCollection services)
    {
        services.TryAddSingleton<IFurionSandboxHostResourceProbe, FurionSandboxHostResourceProbe>();
        services.TryAddSingleton<FurionSandboxHostMetricsSampler>();
        services.AddHostedService(static provider => provider.GetRequiredService<FurionSandboxHostMetricsSampler>());
        services.TryAddSingleton<FurionSandboxHostSystemInspector>();
        services.TryAddSingleton<IFurionSandboxHostMonitor, FurionSandboxHostMonitor>();
    }
}
