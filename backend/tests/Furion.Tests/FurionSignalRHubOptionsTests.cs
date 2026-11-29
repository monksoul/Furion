// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.SignalR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 插件 hub 选项来源与宿主原生配置兼容的测试
/// </summary>
/// <remarks>
/// 宿主原生的 hub 配置要并入插件能看到的选项。
/// 宿主全局配置与逐 hub 配置都要生效。
/// 支持的协议清单不能出现重复项。
/// </remarks>
public sealed class FurionSignalRHubOptionsTests
{
    /// <summary>
    /// 宿主全局 AddSignalR 配置并入插件可见全局选项
    /// </summary>
    [Test]
    public async Task HostGlobalOptions_AreMergedIntoPluginVisibleOptions()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = 12345;
            options.EnableDetailedErrors = true;
            options.KeepAliveInterval = TimeSpan.FromSeconds(7);
        });
        using var host = hostServices.BuildServiceProvider();

        using var plugin = BuildPluginProvider(host, "options-plugin");

        var options = plugin.GetRequiredService<IOptions<HubOptions>>().Value;
        await Assert.That(options.MaximumReceiveMessageSize).IsEqualTo(12345);
        await Assert.That(options.EnableDetailedErrors).IsTrue();
        await Assert.That(options.KeepAliveInterval).IsEqualTo(TimeSpan.FromSeconds(7));
        await Assert.That(options.SupportedProtocols).IsNotNull();
        await Assert.That(options.SupportedProtocols!.Distinct(StringComparer.Ordinal)).Count().IsEqualTo(options.SupportedProtocols!.Count);
    }

    /// <summary>
    /// 宿主全局 IHubFilter 并入插件可见全局选项，插件授权过滤器仍在列
    /// </summary>
    [Test]
    public async Task HostGlobalFilter_IsMergedAlongsidePluginAuthorizationFilter()
    {
        var hostFilter = new HostProbeFilter();
        var hostServices = new ServiceCollection();
        hostServices.AddSignalR(options => options.AddFilter(hostFilter));
        using var host = hostServices.BuildServiceProvider();

        using var plugin = BuildPluginProvider(host, "options-plugin");

        var options = plugin.GetRequiredService<IOptions<HubOptions>>().Value;
        var filters = await ReadHubFilters(options);
        await Assert.That(filters).Contains(hostFilter);
        await Assert.That(filters).Contains(static filter => filter is FurionHubInvocationAuthorizationFilter);
    }

    /// <summary>
    /// 插件逐 hub 选项按原生语义继承已并入宿主全局配置的全局选项
    /// </summary>
    /// <remarks>
    /// 逐 hub 选项在插件容器内构建，宿主逐 hub 配置不跨容器并入，插件逐 hub 配置共用宿主全局档。
    /// </remarks>
    [Test]
    public async Task PluginPerHubOptions_InheritMergedHostGlobalOptions()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddSignalR(options =>
        {
            options.EnableDetailedErrors = true;
            options.MaximumReceiveMessageSize = 4242;
        });
        using var host = hostServices.BuildServiceProvider();

        var services = new ServiceCollection();
        FurionHubAuthorizationSetup.Register(services, "options-plugin", host);
        services.AddSignalR().AddHubOptions<OptionsProbeHub>(static _ => { });
        using var plugin = services.BuildServiceProvider();

        var options = plugin.GetRequiredService<IOptions<HubOptions<OptionsProbeHub>>>().Value;
        await Assert.That(options.EnableDetailedErrors).IsTrue();
        await Assert.That(options.MaximumReceiveMessageSize).IsEqualTo(4242);
        await Assert.That(await ReadHubFilters(options)).Contains(static filter => filter is FurionHubInvocationAuthorizationFilter);
    }

    /// <summary>
    /// 按生产登记构建插件容器并提供器
    /// </summary>
    /// <param name="host">宿主根提供器</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件容器提供器，用完释放</returns>
    private static ServiceProvider BuildPluginProvider(IServiceProvider host, string pluginId)
    {
        var services = new ServiceCollection();
        FurionHubAuthorizationSetup.Register(services, pluginId, host);
        services.AddSignalR();
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 读取 hub 选项里的过滤器清单
    /// </summary>
    /// <remarks>
    /// 过滤器清单为框架内部属性，测试经反射读取。
    /// </remarks>
    /// <param name="options">hub 选项</param>
    /// <returns>过滤器清单</returns>
    private static async Task<List<IHubFilter>> ReadHubFilters(HubOptions options)
    {
        var property = typeof(HubOptions).GetProperty("HubFilters", BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(property).IsNotNull();
        return (List<IHubFilter>)property!.GetValue(options)!;
    }

    /// <summary>
    /// 选项探针 hub
    /// </summary>
    /// <remarks>
    /// 只在选项合并用例里充当探测用的 hub。
    /// 不带任何权限声明，注册后即可调用。
    /// </remarks>
    public sealed class OptionsProbeHub : Hub
    {
        /// <summary>
        /// 返回固定文本
        /// </summary>
        /// <returns>固定文本</returns>
        public string Ping() => "pong";
    }

    /// <summary>
    /// 宿主注册的 hub 过滤器探针
    /// </summary>
    /// <remarks>
    /// 实现体留空，只验证宿主注册的过滤器进了选项清单。
    /// </remarks>
    private sealed class HostProbeFilter : IHubFilter;
}
