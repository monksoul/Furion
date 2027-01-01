// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Collections;

namespace Furion.Plugins.Scope;

/// <summary>
/// 动态服务注册表的解析与按消费方隔离分部
/// </summary>
internal sealed partial class FurionDynamicServiceRegistry
{
    /// <summary>
    /// 解析服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例，动态注册表与宿主容器都未注册时为空</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">同一服务由多个插件提供且非框架标记类型，或动态服务构造超过插件启动限时或抛出非契约异常时抛出</exception>
    public object? GetService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceType == typeof(IServiceProvider))
        {
            return this;
        }

        EnsureBuilt();
        if (IsDynamic(serviceType))
        {
            var bridge = _provider;
            if (bridge.IsActivationChecked(serviceType) && !TryGetNonSingletonDynamicLifetime(serviceType, out _))
            {
                return bridge.GetService(serviceType) ?? _root.GetService(serviceType);
            }

            var resolved = GuardHostActivation(() => bridge.GetService(serviceType) ?? _root.GetService(serviceType), serviceType);
            if (resolved is not null)
            {
                bridge.MarkActivationChecked(serviceType);
            }

            return resolved;
        }

        var hostBridge = _provider;
        return hostBridge.GetService(serviceType) ?? _root.GetService(serviceType);
    }

    /// <summary>
    /// 限时解析一次宿主侧动态服务
    /// </summary>
    /// <typeparam name="T">解析结果类型</typeparam>
    /// <param name="resolve">解析回调</param>
    /// <param name="serviceType">服务类型</param>
    /// <param name="pluginId">指定归属插件，默认空，为空时按登记归属</param>
    /// <returns>解析结果</returns>
    /// <exception cref="FurionPluginOperationException">解析超过插件启动限时或抛出非契约异常时抛出</exception>
    private T GuardHostActivation<T>(Func<T> resolve, Type serviceType, string? pluginId = null)
    {
        var owner = pluginId ?? FindOwner(serviceType) ?? FurionDefaults.BrainId;
        var subject = serviceType.FullName ?? serviceType.Name;
        return FurionPluginWatchdog.GuardActivationWithTimeout(
            resolve,
            owner,
            FurionDefaults.WatchdogActivationPhase,
            subject,
            Logger,
            _activationTimeout,
            _timeProvider);
    }

    /// <summary>
    /// 仅解析动态注册的服务
    /// </summary>
    /// <remarks>
    /// 不回退宿主根容器。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例，未动态注册时为空</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">同一服务由多个插件提供且非框架标记类型，或动态服务构造超过插件启动限时或抛出非契约异常时抛出</exception>
    public object? GetDynamicService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        EnsureBuilt();
        var bridge = _provider;
        if (bridge.IsActivationChecked(serviceType) && !TryGetNonSingletonDynamicLifetime(serviceType, out _))
        {
            return bridge.GetService(serviceType);
        }

        var resolved = GuardHostActivation(() => bridge.GetService(serviceType), serviceType);
        if (resolved is not null)
        {
            bridge.MarkActivationChecked(serviceType);
        }

        return resolved;
    }

    /// <summary>
    /// 仅解析动态注册的服务清单
    /// </summary>
    /// <remarks>
    /// 不回退宿主根容器。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例清单，未动态注册时为空</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">动态服务构造超过插件启动限时或抛出非契约异常时抛出</exception>
    public IEnumerable<object> GetDynamicServices(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        EnsureBuilt();
        var bridge = _provider;
        var services = bridge.IsActivationChecked(serviceType) && !TryGetNonSingletonDynamicLifetime(serviceType, out _)
            ? bridge.GetServices(serviceType).Where(static service => service is not null).ToArray()
            : GuardHostActivation(() => bridge.GetServices(serviceType).Where(static service => service is not null).ToArray(), serviceType);
        if (services.Length > 0)
        {
            bridge.MarkActivationChecked(serviceType);
        }
        foreach (var service in services)
        {
            yield return service;
        }
    }

    /// <inheritdoc />
    object? IServiceProvider.GetService(Type serviceType) => GetService(serviceType);

    /// <summary>
    /// 创建跨插件的请求桥接作用域
    /// </summary>
    /// <remarks>
    /// 插件作用域服务按请求复用、请求结束释放。
    /// 插件单例随插件卸载释放。
    /// </remarks>
    /// <param name="hostRequestServices">宿主请求服务提供器，默认空，为空时不切换宿主回退面</param>
    /// <returns>聚合各插件请求作用域的桥接作用域</returns>
    public IServiceScope CreateScope(IServiceProvider? hostRequestServices = null)
    {
        EnsureBuilt();
        return new FurionDynamicScope(this, hostRequestServices);
    }

    /// <summary>
    /// 在请求作用域内按键解析服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="serviceKey">服务键</param>
    /// <param name="requestScopes">本请求已创建的插件作用域缓存</param>
    /// <returns>最后登记优先命中的键控服务实例，未注册时为空</returns>
    internal object? ResolveRequestKeyedService(Type serviceType, object? serviceKey, ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes)
    {
        EnsureBuilt();
        if (serviceKey is null)
        {
            return ResolveRequestService(serviceType, requestScopes);
        }

        var owners = GetOwners(serviceType);
        if (owners is null || owners.Length == 0)
        {
            return null;
        }

        for (var index = owners.Length - 1; index >= 0; index--)
        {
            var pluginId = owners[index];
            var scope = GetRequestScope(requestScopes, pluginId);
            if (scope.ServiceProvider is IKeyedServiceProvider keyed && keyed.GetKeyedService(serviceType, serviceKey) is { } resolved)
            {
                return resolved;
            }
        }

        return null;
    }

    /// <summary>
    /// 在请求作用域内解析服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="requestScopes">本请求已创建的插件作用域缓存</param>
    /// <returns>最后登记优先命中的服务实例，未注册时为空</returns>
    internal object? ResolveRequestService(Type serviceType, ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes)
    {
        EnsureBuilt();
        var owners = GetOwners(serviceType);
        if (owners is null || owners.Length == 0)
        {
            return null;
        }

        ThrowIfAmbiguous(serviceType, owners);
        for (var index = owners.Length - 1; index >= 0; index--)
        {
            var pluginId = owners[index];
            var scope = GetRequestScope(requestScopes, pluginId);
            if (scope.ServiceProvider.GetService(serviceType) is { } resolved)
            {
                return resolved;
            }
        }

        return null;
    }

    /// <summary>
    /// 判断服务由多个插件提供时是否必须报歧义
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="owners">登记的归属插件标识</param>
    /// <exception cref="FurionPluginOperationException">多个归属且不是框架标记类型时抛出</exception>
    private static void ThrowIfAmbiguous(Type serviceType, string[] owners)
    {
        var distinctOwners = owners.Distinct(StringComparer.Ordinal).ToArray();
        if (distinctOwners.Length > 1 && !IsFrameworkMarkerType(serviceType))
        {
            throw FurionPluginOperationException.CrossPluginAmbiguous(serviceType, distinctOwners);
        }
    }

    /// <summary>
    /// 判断服务类型是否为框架标记类型
    /// </summary>
    /// <remarks>
    /// 框架与基础库类型不判冲突。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>框架标记类型返回真</returns>
    private static bool IsFrameworkMarkerType(Type serviceType)
    {
        var assembly = serviceType.Assembly;
        var name = assembly.GetName().Name;
        return !assembly.IsCollectible
            && name is not null
            && (name.StartsWith("System", StringComparison.Ordinal) || name.StartsWith("Microsoft", StringComparison.Ordinal));
    }

    /// <summary>
    /// 在请求作用域内按键解析服务的全部实例
    /// </summary>
    /// <param name="serviceType">服务项类型</param>
    /// <param name="serviceKey">服务键</param>
    /// <param name="requestScopes">本请求已创建的插件作用域缓存</param>
    /// <returns>各归属插件作用域按键解析出的全部非空实例</returns>
    internal IEnumerable<object> ResolveRequestKeyedServices(Type serviceType, object? serviceKey, ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes)
    {
        EnsureBuilt();
        var owners = GetOwners(serviceType);
        if (owners is null || owners.Length == 0)
        {
            yield break;
        }

        var enumerableType = typeof(IEnumerable<>).MakeGenericType(serviceType);
        foreach (var pluginId in owners)
        {
            var scope = GetRequestScope(requestScopes, pluginId);
            if (scope.ServiceProvider is not IKeyedServiceProvider keyed
                || keyed.GetKeyedService(enumerableType, serviceKey) is not IEnumerable matches)
            {
                continue;
            }

            foreach (var instance in matches)
            {
                if (instance is not null)
                {
                    yield return instance;
                }
            }
        }
    }

    /// <summary>
    /// 在请求作用域内解析服务的全部实例
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="requestScopes">本请求已创建的插件作用域缓存</param>
    /// <returns>各归属插件作用域解析出的全部非空实例</returns>
    internal IEnumerable<object> ResolveRequestServices(Type serviceType, ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes)
    {
        EnsureBuilt();
        var owners = GetOwners(serviceType);
        if (owners is null || owners.Length == 0)
        {
            yield break;
        }

        foreach (var pluginId in owners)
        {
            var scope = GetRequestScope(requestScopes, pluginId);
            foreach (var instance in scope.ServiceProvider.GetServices(serviceType))
            {
                if (instance is not null)
                {
                    yield return instance;
                }
            }
        }
    }

    /// <summary>
    /// 取本请求的插件作用域，没有就新建
    /// </summary>
    /// <param name="requestScopes">本请求已创建的插件作用域缓存</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>本请求内对应插件的作用域</returns>
    internal IServiceScope GetRequestScope(ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes, string pluginId) =>
        requestScopes.GetOrAdd(
            pluginId,
            static (id, registry) => new Lazy<IServiceScope>(() => registry.CreatePluginScope(id), LazyThreadSafetyMode.ExecutionAndPublication),
            this).Value;

    /// <summary>
    /// 读取服务类型的首个归属插件标识
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>首个归属插件标识，无插件注册时为空</returns>
    internal string? FindOwner(Type serviceType)
    {
        EnsureBuilt();
        var owners = GetOwners(serviceType);
        return owners is { Length: > 0 } ? owners[0] : null;
    }

    /// <summary>
    /// 判断服务类型是否有插件动态注册
    /// </summary>
    /// <remarks>
    /// 登记与注销当场生效。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>有插件动态注册时为真</returns>
    internal bool IsDynamic(Type serviceType) => _dynamicTypeCounts.ContainsKey(serviceType);

    /// <summary>
    /// 判断服务类型是否有任何插件登记
    /// </summary>
    /// <remarks>
    /// 与 <see cref="IsDynamic"/> 不同，不排除框架类型。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>有插件登记时为真</returns>
    internal bool HasDynamicRegistration(Type serviceType) => _registrationsByType.ContainsKey(serviceType);

    /// <summary>
    /// 查找捕获宿主作用域服务的插件单例归属
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>归属插件标识，未命中返回空</returns>
    internal string? FindSingletonHostScopedOwner(Type serviceType)
    {
        if (_hostLifetimes is null || !_registrationsByType.TryGetValue(serviceType, out var registrations)
            || registrations.Lifetime != ServiceLifetime.Singleton)
        {
            return null;
        }

        foreach (var owner in registrations.Owners)
        {
            if (!_registrationsByPlugin.TryGetValue(owner, out var descriptors))
            {
                continue;
            }

            ServiceDescriptor[] snapshot;
            lock (_sync)
            {
                snapshot = [.. descriptors];
            }

            foreach (var descriptor in snapshot)
            {
                if (descriptor.ServiceType != serviceType || descriptor.ImplementationType is not { } implementationType)
                {
                    continue;
                }

                foreach (var constructor in implementationType.GetConstructors())
                {
                    if (constructor.GetParameters().Any(parameter => _hostLifetimes.IsScoped(parameter.ParameterType)))
                    {
                        return owner;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 记入一个服务类型的动态登记
    /// </summary>
    /// <remarks>
    /// 开放泛型定义与框架基础设施类型不参与动态注册查询。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    private void TrackDynamicType(Type serviceType)
    {
        if (serviceType.IsGenericTypeDefinition || IsFrameworkInfrastructureType(serviceType))
        {
            return;
        }

        _dynamicTypeCounts.AddOrUpdate(serviceType, 1, static (_, count) => count + 1);
    }

    /// <summary>
    /// 判断服务类型是否为框架自带的基础设施
    /// </summary>
    /// <remarks>
    /// 这类服务不计入动态注册。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>程序集名以 Microsoft 或 System 开头时为真</returns>
    private static bool IsFrameworkInfrastructureType(Type serviceType)
    {
        var origin = serviceType.IsGenericType ? serviceType.GetGenericTypeDefinition() : serviceType;
        var assemblyName = origin.Assembly.GetName().Name;
        if (string.IsNullOrEmpty(assemblyName))
        {
            return false;
        }

        return assemblyName.StartsWith("Microsoft.", StringComparison.Ordinal)
            || assemblyName.StartsWith("System.", StringComparison.Ordinal);
    }

    /// <summary>
    /// 摘除一个服务类型的动态登记
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    private void UntrackDynamicType(Type serviceType)
    {
        if (serviceType.IsGenericTypeDefinition)
        {
            return;
        }

        while (true)
        {
            if (!_dynamicTypeCounts.TryGetValue(serviceType, out var count))
            {
                return;
            }

            if (count > 1)
            {
                if (_dynamicTypeCounts.TryUpdate(serviceType, count - 1, count))
                {
                    return;
                }
            }
            else if (_dynamicTypeCounts.TryRemove(new KeyValuePair<Type, int>(serviceType, count)))
            {
                return;
            }
        }
    }

    /// <summary>
    /// 把一次登记计入服务类型的归属视图
    /// </summary>
    /// <remarks>
    /// 开放泛型定义不参与归属登记。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptor">服务描述</param>
    private void IndexRegistration(string pluginId, ServiceDescriptor descriptor)
    {
        if (descriptor.ServiceType.IsGenericTypeDefinition)
        {
            return;
        }

        _registrationsByType.AddOrUpdate(
            descriptor.ServiceType,
            _ => new FurionDynamicRegistrations([(pluginId, descriptor.Lifetime)]),
            (_, current) => new FurionDynamicRegistrations(current.Entries.Add((pluginId, descriptor.Lifetime))));
    }

    /// <summary>
    /// 从服务类型的归属视图摘除一次登记
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptor">服务描述</param>
    private void UnindexRegistration(string pluginId, ServiceDescriptor descriptor)
    {
        if (descriptor.ServiceType.IsGenericTypeDefinition)
        {
            return;
        }

        while (_registrationsByType.TryGetValue(descriptor.ServiceType, out var current))
        {
            var entries = current.Entries;
            var index = -1;
            for (var cursor = entries.Count - 1; cursor >= 0; cursor--)
            {
                if (string.Equals(entries[cursor].PluginId, pluginId, StringComparison.Ordinal)
                    && entries[cursor].Lifetime == descriptor.Lifetime)
                {
                    index = cursor;
                    break;
                }
            }

            if (index < 0)
            {
                return;
            }

            var updated = entries.RemoveAt(index);
            if (updated.IsEmpty)
            {
                if (_registrationsByType.TryRemove(new KeyValuePair<Type, FurionDynamicRegistrations>(descriptor.ServiceType, current)))
                {
                    return;
                }

                continue;
            }

            if (_registrationsByType.TryUpdate(descriptor.ServiceType, new FurionDynamicRegistrations(updated), current))
            {
                return;
            }
        }
    }

    /// <summary>
    /// 读取服务类型在动态注册面的桥接生存期
    /// </summary>
    /// <remarks>
    /// 同类型多归属时取最后一次登记。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>命中的生存期，未动态注册时为空</returns>
    internal ServiceLifetime? GetDynamicLifetime(Type serviceType)
    {
        EnsureBuilt();
        return GetLifetime(serviceType);
    }

    /// <summary>
    /// 读取服务类型的非单例登记生存期
    /// </summary>
    /// <remarks>
    /// 任一次登记不是单例就不能从根容器取实例。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="lifetime">首个非单例登记的生存期</param>
    /// <returns>存在非单例登记时为真</returns>
    internal bool TryGetNonSingletonDynamicLifetime(Type serviceType, out ServiceLifetime lifetime)
    {
        EnsureBuilt();
        if (_registrationsByType.TryGetValue(serviceType, out var registrations))
        {
            return registrations.TryGetFirstNonSingleton(out lifetime);
        }

        lifetime = default;
        return false;
    }

    /// <summary>
    /// 判断服务类型是否为按消费方隔离的服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>有插件按消费方隔离注册这个类型时为真</returns>
    internal bool IsPerConsumer(Type serviceType) => _perConsumerView.Owners.ContainsKey(serviceType);

    /// <summary>
    /// 解析按消费方隔离的服务
    /// </summary>
    /// <remarks>
    /// 每个消费方一份，提供方或消费方卸载时释放。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <returns>服务实例，没有提供方时为空</returns>
    internal object? ResolveForConsumer(Type serviceType, string consumerPluginId)
    {
        var snapshot = _perConsumerView;
        if (!snapshot.Owners.TryGetValue(serviceType, out var owners))
        {
            return null;
        }

        var index = snapshot.Index;
        foreach (var owner in owners)
        {
            if (!index.TryGetValue((serviceType, owner), out var registration))
            {
                continue;
            }

            var instance = GetOrAddPerConsumer((owner, consumerPluginId, serviceType), owner, registration, consumerPluginId);
            if (instance is not null)
            {
                return instance;
            }
        }

        return null;
    }

    /// <summary>
    /// 取或建一个按消费方隔离的单例
    /// </summary>
    /// <remarks>
    /// 并发首次解析产生的落选实例当场限时释放。
    /// </remarks>
    /// <param name="key">缓存键，含提供方、消费方与服务类型</param>
    /// <param name="owner">提供方插件标识</param>
    /// <param name="registration">注册描述</param>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <returns>被采纳的单例实例，登记已摘除时为空</returns>
    private object? GetOrAddPerConsumer((string Owner, string Consumer, Type Service) key, string owner, FurionPerConsumerRegistration registration, string consumerPluginId)
    {
        if (_perConsumerSingletons.TryGetValue(key, out var cached))
        {
            return cached;
        }

        if (!_perConsumerView.Index.ContainsKey((key.Service, owner)))
        {
            return null;
        }

        var created = CreateForConsumer(owner, registration, consumerPluginId);
        var adopted = _perConsumerSingletons.GetOrAdd(key, created);
        if (!ReferenceEquals(adopted, created))
        {
            var dropCall = new FurionPluginGuardCall(owner, FurionDefaults.WatchdogDisposePhase, _disposeTimeout, Logger, _timeProvider);
            FurionPluginWatchdog.DisposeResource(created, dropCall);
            return adopted;
        }

        if (!_perConsumerView.Index.ContainsKey((key.Service, owner)))
        {
            if (_perConsumerSingletons.TryRemove(key, out var removed))
            {
                var staleCall = new FurionPluginGuardCall(owner, FurionDefaults.WatchdogDisposePhase, _disposeTimeout, Logger, _timeProvider);
                FurionPluginWatchdog.DisposeResource(removed, staleCall);
            }

            return null;
        }

        return adopted;
    }

    /// <summary>
    /// 调用工厂创建一个按消费方隔离的实例
    /// </summary>
    /// <param name="owner">提供方插件标识</param>
    /// <param name="registration">注册描述</param>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <returns>服务实例</returns>
    private object CreateForConsumer(string owner, FurionPerConsumerRegistration registration, string consumerPluginId)
    {
        var subject = registration.ServiceType.FullName ?? registration.ServiceType.Name;
        var frames = EnterActivation(owner, registration.ServiceType);
        try
        {
            return FurionPluginWatchdog.GuardActivation(
                () => registration.PerConsumerFactory(new FurionConsumerContext(consumerPluginId, GetPluginProvider(owner), GetRootActivationView(consumerPluginId))),
                owner, FurionDefaults.WatchdogActivationPhase, subject, Logger)!;
        }
        finally
        {
            ExitActivation(frames);
        }
    }

    /// <summary>
    /// 取插件的自有服务提供器
    /// </summary>
    /// <remarks>
    /// 只含对应插件注册，不回退宿主根容器。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件自有容器，未注册任何服务时为空容器</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IServiceProvider GetPluginProvider(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        EnsurePluginContainers();
        if (_pluginProviders.TryGetValue(pluginId, out var provider))
        {
            return provider;
        }

        lock (_sync)
        {
            if (_pluginProviders.TryGetValue(pluginId, out provider))
            {
                return provider;
            }

            if (!_registrationsByPlugin.TryGetValue(pluginId, out var descriptors))
            {
                return s_emptyProvider;
            }

            provider = BuildPlugin(pluginId, [.. descriptors]);
            _pluginProviders[pluginId] = provider;
            _dirtyPlugins.Remove(pluginId);
            return provider;
        }
    }

    /// <summary>
    /// 仅解析插件自有的动态注册
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例，对应插件未注册时为空</returns>
    /// <exception cref="ArgumentNullException">插件标识为空或服务类型为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">动态服务构造超过插件启动限时或抛出非契约异常时抛出</exception>
    public object? GetPluginService(string pluginId, Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsDynamic(serviceType))
        {
            return GuardHostActivation(() => GetPluginProvider(pluginId).GetService(serviceType), serviceType, pluginId);
        }

        return GetPluginProvider(pluginId).GetService(serviceType);
    }

    /// <summary>
    /// 创建插件的请求作用域
    /// </summary>
    /// <remarks>
    /// 回退面只含宿主，不含其他插件贡献。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件自有容器的请求作用域</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IServiceScope CreatePluginScope(string pluginId) => GetPluginProvider(pluginId).CreateScope();

    /// <summary>
    /// 按最新登记重建自有容器与全局桥接容器
    /// </summary>
    private void EnsureBuilt()
    {
        EnsurePluginContainers();
        EnsureGlobalBridge();
    }

    /// <summary>
    /// 按最新登记重建发生变更插件的自有容器
    /// </summary>
    private void EnsurePluginContainers()
    {
        if (!_dirty)
        {
            return;
        }

        lock (_sync)
        {
            if (!_dirty)
            {
                return;
            }

            foreach (var pluginId in _dirtyPlugins)
            {
                if (_pluginProviders.TryGetValue(pluginId, out var oldPlugin))
                {
                    RetireProvider(pluginId, oldPlugin);
                }

                var descriptors = _registrationsByPlugin.TryGetValue(pluginId, out var pluginDescriptors) ? new List<ServiceDescriptor>(pluginDescriptors) : [];
                _pluginProviders[pluginId] = BuildPlugin(pluginId, descriptors);
            }

            _dirtyPlugins.Clear();
            _dirty = false;
        }
    }

    /// <summary>
    /// 把被替换的容器挂起，等插件卸载时再释放
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="provider">被替换的容器</param>
    private void RetireProvider(string pluginId, IServiceProvider provider)
    {
        var queue = _retiredProviders.GetOrAdd(pluginId, static _ => new ConcurrentQueue<IServiceProvider>());
        queue.Enqueue(provider);
    }

    /// <summary>
    /// 释放插件名下全部已退役容器
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    private void ReleaseRetiredProviders(string pluginId)
    {
        if (!_retiredProviders.TryRemove(pluginId, out var queue))
        {
            return;
        }

        while (queue.TryDequeue(out var provider))
        {
            ReleasePluginContainer(pluginId, provider);
        }
    }

    /// <summary>
    /// 按最新登记重建全局桥接容器
    /// </summary>
    private void EnsureGlobalBridge()
    {
        if (!_bridgeDirty)
        {
            return;
        }

        lock (_sync)
        {
            if (!_bridgeDirty)
            {
                return;
            }

            _provider = RebuildGlobalBridge();
            _bridgeDirty = false;
        }
    }

    /// <summary>
    /// 重建宿主侧全局桥接提供器
    /// </summary>
    /// <returns>全局桥接提供器</returns>
    private FurionDynamicBridge RebuildGlobalBridge()
    {
        return new FurionDynamicBridge(GetOwners, GetPluginProvider);
    }
}
