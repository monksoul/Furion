// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Scope;

/// <summary>
/// 先查宿主再查插件注册的请求级服务提供器
/// </summary>
/// <remarks>
/// 复数服务返回宿主实例在前、插件实例在后的合并数组。
/// 插件服务随请求结束释放。
/// 插件代码解析单个宿主控制面服务或别的插件的管理面契约得到空，宿主自身解析不受影响。
/// </remarks>
/// <param name="host">本次请求的宿主作用域服务提供器</param>
/// <param name="registry">动态服务注册表</param>
/// <param name="scopeFactory">桥接作用域工厂，默认空，为空时按注册表创建</param>
/// <param name="isProtectedAdministrationContract">判断管理面契约对消费者是否受保护，默认空时不做这项检查</param>
internal sealed class FurionRequestServiceProvider(IServiceProvider host, FurionDynamicServiceRegistry registry, Func<IServiceProvider, IServiceScope>? scopeFactory = null, Func<string?, Type, bool>? isProtectedAdministrationContract = null) : IServiceProvider, IKeyedServiceProvider, IServiceProviderIsService, IServiceProviderIsKeyedService, IDisposable, IAsyncDisposable
{
    /// <summary>
    /// 纯宿主请求作用域
    /// </summary>
    /// <remarks>
    /// 不含其他插件的贡献。
    /// </remarks>
    public IServiceProvider HostServices => host;

    /// <summary>
    /// 桥接作用域工厂
    /// </summary>
    private readonly Func<IServiceProvider, IServiceScope> _scopeFactory = scopeFactory ?? (provider => registry.CreateScope(provider));

    /// <summary>
    /// 作用域创建与释放共用的锁
    /// </summary>
    private readonly Lock _scopeSync = new();

    /// <summary>
    /// 已建好的动态注册作用域
    /// </summary>
    private IServiceScope? _scope;

    /// <summary>
    /// 释放标记
    /// </summary>
    private bool _disposed;

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public object? GetService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsDeniedInPluginCode(serviceType))
        {
            return null;
        }

        if (serviceType == typeof(IServiceProvider))
        {
            return this;
        }

        if (serviceType == typeof(IServiceScopeFactory))
        {
            return host.GetService(typeof(IServiceScopeFactory));
        }

        if (serviceType == typeof(IServiceProviderIsService) || serviceType == typeof(IServiceProviderIsKeyedService))
        {
            return this;
        }

        if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            return CombineEnumerables(serviceType);
        }

        var resolved = host.GetService(serviceType);
        if (resolved is not null)
        {
            return resolved;
        }

        if (!HasPluginRegistration(serviceType))
        {
            return null;
        }

        if (registry.FindSingletonHostScopedOwner(serviceType) is { } owner)
        {
            throw FurionPluginOperationException.ActivationFailed(
                owner,
                FurionDefaults.WatchdogActivationPhase,
                serviceType.FullName ?? serviceType.Name,
                new InvalidOperationException("A plugin singleton cannot capture a host scoped service."));
        }

        return AcquireScope().ServiceProvider.GetService(serviceType);
    }

    /// <summary>
    /// 取本请求的动态注册作用域，未建时创建
    /// </summary>
    /// <returns>动态注册作用域</returns>
    /// <exception cref="ObjectDisposedException">本视图已释放时抛出</exception>
    private IServiceScope AcquireScope()
    {
        lock (_scopeSync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _scope ??= _scopeFactory(host);
        }
    }

    /// <summary>
    /// 判断服务类型是否有插件登记
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>有插件登记时为真</returns>
    private bool HasPluginRegistration(Type serviceType) =>
        registry.HasDynamicRegistration(serviceType) || registry.IsPerConsumer(serviceType);

    /// <summary>
    /// 合并宿主与各插件请求作用域的复数服务
    /// </summary>
    /// <param name="enumerableType">复数服务类型</param>
    /// <returns>宿主实例在前、插件实例在后的强类型数组</returns>
    private object CombineEnumerables(Type enumerableType)
    {
        var itemType = enumerableType.GetGenericArguments()[0];
        var hostArray = (Array?)host.GetService(enumerableType) ?? Array.CreateInstance(itemType, 0);
        if (!HasPluginRegistration(itemType))
        {
            return hostArray;
        }

        var bridgeArray = (Array?)AcquireScope().ServiceProvider.GetService(enumerableType) ?? Array.CreateInstance(itemType, 0);
        if (bridgeArray.Length == 0)
        {
            return hostArray;
        }

        var merged = Array.CreateInstance(itemType, hostArray.Length + bridgeArray.Length);
        Array.Copy(hostArray, merged, hostArray.Length);
        Array.Copy(bridgeArray, 0, merged, hostArray.Length, bridgeArray.Length);
        return merged;
    }

    /// <summary>
    /// 在本请求内按插件标识解析服务
    /// </summary>
    /// <remarks>
    /// 只解析对应插件的注册，随请求结束释放。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>插件作用域服务实例，未注册时为空</returns>
    internal object? ResolvePluginService(string pluginId, Type serviceType)
        => AcquireScope() is FurionDynamicScope dynamicScope ? dynamicScope.ResolvePluginService(pluginId, serviceType) : null;

    /// <inheritdoc />
    public object? GetKeyedService(Type serviceType, object? serviceKey)
    {
        if (IsDeniedInPluginCode(serviceType))
        {
            return null;
        }

        if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            return CombineKeyedEnumerables(serviceType, serviceKey);
        }

        var resolved = (host as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);
        if (resolved is not null)
        {
            return resolved;
        }

        return HasPluginRegistration(serviceType) ? (AcquireScope().ServiceProvider as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey) : null;
    }

    /// <summary>
    /// 合并宿主与各插件请求作用域的按键复数服务
    /// </summary>
    /// <param name="enumerableType">复数服务类型</param>
    /// <param name="serviceKey">服务键</param>
    /// <returns>宿主实例在前、插件实例在后的强类型数组</returns>
    private object CombineKeyedEnumerables(Type enumerableType, object? serviceKey)
    {
        var itemType = enumerableType.GetGenericArguments()[0];
        var hostArray = (Array?)(host as IKeyedServiceProvider)?.GetKeyedService(enumerableType, serviceKey) ?? Array.CreateInstance(itemType, 0);
        if (!HasPluginRegistration(itemType))
        {
            return hostArray;
        }

        var bridgeArray = (Array?)(AcquireScope().ServiceProvider as IKeyedServiceProvider)?.GetKeyedService(enumerableType, serviceKey) ?? Array.CreateInstance(itemType, 0);
        if (bridgeArray.Length == 0)
        {
            return hostArray;
        }

        var merged = Array.CreateInstance(itemType, hostArray.Length + bridgeArray.Length);
        Array.Copy(hostArray, merged, hostArray.Length);
        Array.Copy(bridgeArray, 0, merged, hostArray.Length, bridgeArray.Length);
        return merged;
    }

    /// <summary>
    /// 判断宿主或插件能否解析服务类型
    /// </summary>
    /// <remarks>
    /// 只检查登记，不创建任何实例。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>可解析时为真</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public bool IsService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsDeniedInPluginCode(serviceType))
        {
            return false;
        }

        if (serviceType == typeof(IServiceProvider)
            || serviceType == typeof(IServiceScopeFactory)
            || serviceType == typeof(IServiceProviderIsService)
            || serviceType == typeof(IServiceProviderIsKeyedService))
        {
            return true;
        }

        if ((host.GetService(typeof(IServiceProviderIsService)) as IServiceProviderIsService)?.IsService(serviceType) == true)
        {
            return true;
        }

        var itemType = serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? serviceType.GetGenericArguments()[0]
            : serviceType;
        return registry.HasDynamicRegistration(itemType) || registry.IsPerConsumer(itemType);
    }

    /// <summary>
    /// 判断宿主或插件能否按键解析服务类型
    /// </summary>
    /// <remarks>
    /// 只检查登记，不创建任何实例。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="serviceKey">服务键</param>
    /// <returns>可解析时为真</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public bool IsKeyedService(Type serviceType, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsDeniedInPluginCode(serviceType))
        {
            return false;
        }

        if ((host as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true)
        {
            return true;
        }

        var itemType = serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? serviceType.GetGenericArguments()[0]
            : serviceType;
        return registry.HasDynamicRegistration(itemType) || registry.IsPerConsumer(itemType);
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">宿主与插件都没有注册对应键的服务时抛出</exception>
    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) => GetKeyedService(serviceType, serviceKey) ?? throw new InvalidOperationException($"No service for type '{serviceType}' with key '{serviceKey}' has been registered.");

    /// <summary>
    /// 异步释放动态注册桥接作用域
    /// </summary>
    /// <remarks>
    /// 重复调用返回已完成任务。
    /// </remarks>
    public ValueTask DisposeAsync()
    {
        IServiceScope? scope;
        lock (_scopeSync)
        {
            if (_disposed)
            {
                return ValueTask.CompletedTask;
            }

            _disposed = true;
            scope = _scope;
        }

        return scope switch
        {
            IAsyncDisposable asyncDisposable => asyncDisposable.DisposeAsync(),
            null => ValueTask.CompletedTask,
            _ => DisposeScope(scope)
        };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        IServiceScope? scope;
        lock (_scopeSync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            scope = _scope;
        }

        scope?.Dispose();
    }

    /// <summary>
    /// 判断是否在插件代码执行期拒绝解析
    /// </summary>
    /// <remarks>
    /// 只在插件代码执行期拒绝宿主控制面服务与别的插件的管理面契约，宿主自身解析照常。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>拒绝解析时为真</returns>
    private bool IsDeniedInPluginCode(Type serviceType)
    {
        if (!FurionPluginCallbackContext.IsActive)
        {
            return false;
        }

        if (FurionHostSurfaceBoundary.ControlSurfaceServiceTypes.Contains(serviceType))
        {
            return true;
        }

        if (isProtectedAdministrationContract is null)
        {
            return false;
        }

        var itemType = serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? serviceType.GetGenericArguments()[0]
            : serviceType;
        return isProtectedAdministrationContract(FurionAmbientPluginContext.GetPluginId(), itemType);
    }

    /// <summary>
    /// 同步释放作用域
    /// </summary>
    /// <param name="scope">动态注册作用域</param>
    private static ValueTask DisposeScope(IServiceScope scope)
    {
        scope.Dispose();
        return ValueTask.CompletedTask;
    }
}
