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
/// 插件数据目录没有父目录时审计退回插件数据目录，卸载会一并删除。
/// 登记应用设置存储并订阅插件卸载，卸载后摘掉对应菜单条目。
/// </remarks>
public sealed class FurionSandboxModule : IFurionModule
{
    /// <summary>
    /// 管理审计目录名
    /// </summary>
    private const string AuditDirectoryName = "management-audit";

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">模块构建上下文为空时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.TryAddSingleton(provider =>
        {
            var pluginDataPath = provider.GetRequiredService<IFurionPluginEnvironment>().DataPath;
            return new FurionSandboxAuditStore(ResolveAuditDirectory(pluginDataPath), provider.GetService<ILogger<FurionSandboxAuditStore>>());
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
    /// 解析管理审计目录
    /// </summary>
    /// <remarks>
    /// 审计目录取插件数据目录父目录下的 <c>management-audit</c>。
    /// 插件数据目录被删除时审计目录不受影响。
    /// 取不到父目录时退回插件数据目录本身。
    /// </remarks>
    /// <param name="pluginDataPath">插件数据目录</param>
    /// <returns>审计目录路径</returns>
    /// <exception cref="ArgumentNullException">插件数据目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件数据目录为空或只含空白时抛出</exception>
    internal static string ResolveAuditDirectory(string pluginDataPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginDataPath);
        var parent = Path.GetDirectoryName(pluginDataPath);
        return Path.Combine(string.IsNullOrEmpty(parent) ? pluginDataPath : parent, AuditDirectoryName);
    }

    /// <summary>
    /// 登记宿主监控服务、垃圾回收执行面与采样后台服务
    /// </summary>
    /// <param name="services">服务集合</param>
    internal static void AddHostMonitoring(IServiceCollection services)
    {
        services.TryAddSingleton<IFurionSandboxHostResourceProbe, FurionSandboxHostResourceProbe>();
        services.TryAddSingleton<IFurionSandboxGarbageCollector, FurionSandboxGarbageCollector>();
        services.TryAddSingleton<FurionSandboxHostMetricsSampler>();
        services.AddHostedService(static provider => provider.GetRequiredService<FurionSandboxHostMetricsSampler>());
        services.TryAddSingleton<FurionSandboxHostSystemInspector>();
        services.TryAddSingleton<IFurionSandboxHostMonitor, FurionSandboxHostMonitor>();
    }
}
