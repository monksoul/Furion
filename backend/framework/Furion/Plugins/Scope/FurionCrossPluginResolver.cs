// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;

namespace Furion.Plugins.Scope;

/// <summary>
/// 跨插件服务解析器
/// </summary>
/// <remarks>
/// 动态契约只支持单例。
/// </remarks>
internal sealed class FurionCrossPluginResolver
{
    /// <summary>
    /// 动态服务注册表
    /// </summary>
    private readonly FurionDynamicServiceRegistry _registry;

    /// <summary>
    /// 初始化跨插件解析器
    /// </summary>
    /// <param name="registry">动态服务注册表</param>
    /// <exception cref="ArgumentNullException">注册表为空时抛出</exception>
    public FurionCrossPluginResolver(FurionDynamicServiceRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <summary>
    /// 判断是否存在可解析的跨插件提供方
    /// </summary>
    /// <remarks>
    /// 只查注册面，不创建实例。
    /// 共享契约类型没有提供方时返回假。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>存在提供方时为真</returns>
    public bool CanResolve(Type serviceType) =>
        _registry.IsPerConsumer(serviceType) || _registry.IsDynamic(serviceType);

    /// <summary>
    /// 解析别的插件提供的服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <returns>跨插件解析结果，不是插件契约类型时为空</returns>
    /// <exception cref="FurionPluginOperationException">动态契约不是单例或同一契约有多个提供方时抛出</exception>
    public FurionCrossPluginResult? Resolve(Type serviceType, string consumerPluginId)
    {
        if (_registry.IsPerConsumer(serviceType))
        {
            return new FurionCrossPluginResult(_registry.ResolveForConsumer(serviceType, consumerPluginId));
        }

        if (_registry.IsDynamic(serviceType))
        {
            if (_registry.GetDynamicLifetime(serviceType) is { } lifetime && lifetime != ServiceLifetime.Singleton)
            {
                throw FurionPluginOperationException.CrossPluginLifetimeUnsupported(consumerPluginId, serviceType,
                    lifetime);
            }

            return new FurionCrossPluginResult(_registry.GetDynamicService(serviceType));
        }

        return FurionSharedContracts.Contains(serviceType.Assembly.GetName().Name ?? string.Empty)
            ? new FurionCrossPluginResult(null)
            : null;
    }

    /// <summary>
    /// 解析各归属插件动态注册的全部服务实例
    /// </summary>
    /// <remarks>
    /// 按归属登记顺序返回。
    /// 未动态登记时为空。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <returns>各归属插件提供的实例</returns>
    /// <exception cref="FurionPluginOperationException">动态契约存在非单例登记时抛出</exception>
    public IEnumerable<object> ResolveAll(Type serviceType, string consumerPluginId)
    {
        if (!_registry.IsDynamic(serviceType))
        {
            return [];
        }

        return _registry.TryGetNonSingletonDynamicLifetime(serviceType, out var lifetime)
            ? throw FurionPluginOperationException.CrossPluginLifetimeUnsupported(consumerPluginId, serviceType,
                lifetime)
            : _registry.GetDynamicServices(serviceType);
    }
}
