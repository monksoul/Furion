// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 一次请求内按插件分别解析服务的作用域
/// </summary>
/// <remarks>
/// 每个插件在本请求里各有一份作用域，按插件标识复用。
/// 插件作用域服务随请求结束释放，插件单例随插件卸载释放。
/// 释放可重复调用，只有第一次有动作。
/// </remarks>
internal sealed class FurionDynamicScope : IServiceScope, IAsyncDisposable
{
    /// <summary>
    /// 动态服务注册表
    /// </summary>
    private readonly FurionDynamicServiceRegistry _registry;

    /// <summary>
    /// 本次请求的宿主作用域句柄
    /// </summary>
    private readonly FurionRequestHostHandle? _hostHandle;

    /// <summary>
    /// 本次请求的宿主作用域句柄
    /// </summary>
    /// <remarks>
    /// 释放后清空句柄内的服务提供器，句柄本身仍可引用。
    /// </remarks>
    internal FurionRequestHostHandle? HostHandle => _hostHandle;

    /// <summary>
    /// 本请求已创建的插件作用域
    /// </summary>
    private readonly ConcurrentDictionary<string, Lazy<IServiceScope>> _pluginScopes = new(StringComparer.Ordinal);

    /// <summary>
    /// 释放标记，重复释放无动作
    /// </summary>
    private int _disposed;

    /// <summary>
    /// 初始化跨插件请求桥接作用域
    /// </summary>
    /// <param name="registry">动态服务注册表</param>
    /// <param name="hostRequestServices">宿主作用域服务提供器，默认空，空时不切换回退面</param>
    public FurionDynamicScope(FurionDynamicServiceRegistry registry, IServiceProvider? hostRequestServices = null)
    {
        _registry = registry;
        _hostHandle = hostRequestServices is null ? null : new FurionRequestHostHandle(hostRequestServices);
        ServiceProvider = new RequestBridgeServiceProvider(registry, _pluginScopes, _hostHandle);
    }

    /// <summary>
    /// 桥接服务提供器
    /// </summary>
    public IServiceProvider ServiceProvider { get; }

    /// <summary>
    /// 异步释放本请求创建的全部插件作用域
    /// </summary>
    /// <remarks>
    /// 单个插件释放挂死或抛错不阻断其余插件与请求收尾。
    /// </remarks>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        _hostHandle?.Clear();
        return _registry.DisposeRequestScopesAsync(_pluginScopes);
    }

    /// <summary>
    /// 同步释放本请求创建的全部插件作用域
    /// </summary>
    /// <remarks>
    /// 单个插件释放挂死或抛错不阻断其余插件与请求收尾。
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _hostHandle?.Clear();
        _registry.DisposeRequestScopes(_pluginScopes);
    }

    /// <summary>
    /// 在本请求内按插件标识解析服务
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>插件作用域服务实例，未注册时为空</returns>
    internal object? ResolvePluginService(string pluginId, Type serviceType)
    {
        using (_registry.BeginRequestHostScope(_hostHandle))
        {
            return _registry.GetRequestScope(_pluginScopes, pluginId).ServiceProvider.GetService(serviceType);
        }
    }

    /// <summary>
    /// 请求桥接服务提供器
    /// </summary>
    /// <remarks>
    /// 只解析动态注册的插件服务，不回退宿主根容器。
    /// </remarks>
    /// <param name="registry">运行时动态服务注册表</param>
    /// <param name="requestScopes">本请求已创建的插件作用域</param>
    /// <param name="handle">本次请求的宿主作用域句柄，空表示不切换宿主回退面</param>
    private sealed class RequestBridgeServiceProvider(FurionDynamicServiceRegistry registry, ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes, FurionRequestHostHandle? handle) : IServiceProvider, IKeyedServiceProvider
    {
        /// <summary>
        /// 按归属插件的请求作用域解析服务
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        /// <returns>插件作用域服务实例或复数数组，未注册时为空</returns>
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IServiceProvider))
            {
                return this;
            }

            if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                return ResolveEnumerable(serviceType);
            }

            using (registry.BeginRequestHostScope(handle))
            {
                return registry.ResolveRequestService(serviceType, requestScopes);
            }
        }

        /// <summary>
        /// 按归属插件的请求作用域按键解析服务
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        /// <param name="serviceKey">服务键</param>
        /// <returns>插件作用域键控服务实例或复数聚合数组，未注册时为空</returns>
        public object? GetKeyedService(Type serviceType, object? serviceKey)
        {
            if (serviceKey is null)
            {
                return GetService(serviceType);
            }

            if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                return ResolveKeyedEnumerable(serviceType, serviceKey);
            }

            using (registry.BeginRequestHostScope(handle))
            {
                return registry.ResolveRequestKeyedService(serviceType, serviceKey, requestScopes);
            }
        }

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">没有注册对应键的服务时抛出</exception>
        public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
            GetKeyedService(serviceType, serviceKey) ?? throw new InvalidOperationException($"No service for type '{serviceType}' with key '{serviceKey}' has been registered.");

        /// <summary>
        /// 聚合各插件复数服务为强类型数组
        /// </summary>
        /// <param name="enumerableType">复数服务类型</param>
        /// <returns>强类型实例数组，无注册时为空数组</returns>
        private object ResolveEnumerable(Type enumerableType)
        {
            var itemType = enumerableType.GetGenericArguments()[0];
            using (registry.BeginRequestHostScope(handle))
            {
                var instances = registry.ResolveRequestServices(itemType, requestScopes).ToList();
                var array = Array.CreateInstance(itemType, instances.Count);
                for (var index = 0; index < instances.Count; index++)
                {
                    array.SetValue(instances[index], index);
                }

                return array;
            }
        }

        /// <summary>
        /// 按键聚合各插件的复数服务为强类型数组
        /// </summary>
        /// <param name="enumerableType">复数服务类型</param>
        /// <param name="serviceKey">服务键</param>
        /// <returns>强类型实例数组，无注册时为空数组</returns>
        private object ResolveKeyedEnumerable(Type enumerableType, object serviceKey)
        {
            var itemType = enumerableType.GetGenericArguments()[0];
            using (registry.BeginRequestHostScope(handle))
            {
                var instances = registry.ResolveRequestKeyedServices(itemType, serviceKey, requestScopes).ToList();
                var array = Array.CreateInstance(itemType, instances.Count);
                for (var index = 0; index < instances.Count; index++)
                {
                    array.SetValue(instances[index], index);
                }

                return array;
            }
        }
    }
}
