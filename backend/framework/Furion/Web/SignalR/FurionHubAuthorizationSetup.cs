// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Furion.Web.SignalR;

/// <summary>
/// 给插件容器登记 hub 授权配置
/// </summary>
/// <remarks>
/// 插件调用 <c>AddSignalR</c> 时登记才生效。
/// 宿主的全局 hub 配置和全局过滤器并入插件可见的配置。
/// 插件自己的配置覆盖宿主配置，宿主为单个 hub 写的配置不跨容器并入。
/// </remarks>
internal static class FurionHubAuthorizationSetup
{
    /// <summary>
    /// 为插件容器登记 hub 选项配置
    /// </summary>
    /// <param name="services">插件服务集合</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="host">宿主根服务提供者</param>
    /// <exception cref="ArgumentNullException">服务集合、插件标识或宿主为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static void Register(IServiceCollection services, string pluginId, IServiceProvider host)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(host);
        var hostOptions = host.GetService<FurionOptions>();
        var invocationTimeout = hostOptions?.PluginCall.InvocationTimeout ?? FurionDefaults.PluginInvocationTimeout;
        var requireAuthorization = hostOptions?.Security.RequirePluginAuthorization ?? false;
        services.AddSingleton<IConfigureOptions<HubOptions>>(new FurionHubOptionsSetup(pluginId, new FurionHostHubOptionsBridge(host), invocationTimeout, requireAuthorization));
    }

    /// <summary>
    /// 从宿主读取原生 hub 选项配置
    /// </summary>
    /// <param name="provider">宿主根服务提供者</param>
    private sealed class FurionHostHubOptionsBridge(IServiceProvider provider)
    {
        /// <summary>
        /// 把宿主全局 hub 选项配置并入目标选项
        /// </summary>
        /// <param name="options">目标全局 hub 选项</param>
        public void ApplyGlobal(HubOptions options)
        {
            foreach (var configure in provider.GetServices<IConfigureOptions<HubOptions>>())
            {
                if (configure is HubOptionsSetup)
                {
                    continue;
                }

                configure.Configure(options);
            }
        }
    }

    /// <summary>
    /// 插件容器的全局 hub 配置
    /// </summary>
    /// <remarks>
    /// 每个插件容器各有一份，互不影响。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="bridge">读取宿主原生 hub 选项的对象</param>
    /// <param name="invocationTimeout">插件调用限时</param>
    /// <param name="requireAuthorization">是否要求未声明权限的 hub 调用已登录</param>
    private sealed class FurionHubOptionsSetup(string pluginId, FurionHostHubOptionsBridge bridge, TimeSpan invocationTimeout, bool requireAuthorization) : IConfigureOptions<HubOptions>
    {
        /// <inheritdoc />
        /// <exception cref="ArgumentNullException">全局 hub 选项为空时抛出</exception>
        public void Configure(HubOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            bridge.ApplyGlobal(options);
            options.AddFilter(new FurionHubInvocationAuthorizationFilter(pluginId, invocationTimeout, requireAuthorization));
        }
    }
}
