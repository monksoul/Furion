// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Scope;

/// <summary>
/// 按插件标识构造插件身份
/// </summary>
/// <remarks>
/// 每次查询新建一个身份对象。
/// </remarks>
internal sealed class FurionPluginIdentityProvider : IFurionPluginIdentityProvider
{
    /// <summary>
    /// 服务提供器
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 初始化身份提供器
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <param name="options">大脑配置，默认空，为空时用默认路由前缀</param>
    /// <exception cref="ArgumentNullException">服务提供器为空时抛出</exception>
    public FurionPluginIdentityProvider(IServiceProvider services, FurionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _routePrefix = options?.RoutePrefix ?? FurionDefaults.RoutePrefix;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IFurionPluginIdentity Get(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return GetIdentity(pluginId);
    }

    /// <summary>
    /// 获取指定插件的身份实现
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件身份实现</returns>
    internal FurionPluginIdentity GetIdentity(string pluginId) => new(pluginId, _services.GetRequiredService<IFurionPluginRegistry>(), _routePrefix);
}
