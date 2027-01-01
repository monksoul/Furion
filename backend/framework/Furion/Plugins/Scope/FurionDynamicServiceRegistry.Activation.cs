// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Collections.Immutable;

namespace Furion.Plugins.Scope;

/// <summary>
/// 动态服务注册表的插件激活范围分部
/// </summary>
internal sealed partial class FurionDynamicServiceRegistry
{
    /// <summary>
    /// 读取服务类型的归属插件标识
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>归属插件标识，按登记顺序，未动态登记时为空</returns>
    internal string[]? GetOwners(Type serviceType) =>
        _registrationsByType.TryGetValue(serviceType, out var registrations) ? registrations.Owners : null;

    /// <summary>
    /// 读取服务类型最后一次登记的生存期
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>命中的生存期，未动态登记时为空</returns>
    private ServiceLifetime? GetLifetime(Type serviceType) =>
        _registrationsByType.TryGetValue(serviceType, out var registrations) ? registrations.Lifetime : null;

    /// <summary>
    /// 宿主侧动态服务桥接提供器
    /// </summary>
    /// <param name="ownersOf">读取服务类型的归属插件标识</param>
    /// <param name="resolveOwner">按插件标识取插件自有容器</param>
    private sealed class FurionDynamicBridge(Func<Type, string[]?> ownersOf, Func<string, IServiceProvider> resolveOwner) : IServiceProvider
    {
        /// <summary>
        /// 当前桥接容器中已限时激活的服务类型
        /// </summary>
        private readonly ConcurrentDictionary<Type, byte> _activationChecked = new();

        /// <summary>
        /// 判断服务类型是否已在当前桥接容器中激活
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        /// <returns>已激活时返回真</returns>
        internal bool IsActivationChecked(Type serviceType) => _activationChecked.ContainsKey(serviceType);

        /// <summary>
        /// 记录服务类型已在当前桥接容器中激活
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        internal void MarkActivationChecked(Type serviceType) => _activationChecked.TryAdd(serviceType, 0);

        /// <summary>
        /// 解析服务
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        /// <returns>服务实例，未登记或归属容器没有对应服务时为空</returns>
        /// <exception cref="FurionPluginOperationException">同一服务由多个插件提供且非框架标记类型时抛出</exception>
        public object? GetService(Type serviceType)
        {
            var pluginIds = ownersOf(serviceType);
            if (pluginIds is null || pluginIds.Length == 0)
            {
                return null;
            }

            var distinctOwners = pluginIds.Distinct(StringComparer.Ordinal).ToArray();
            if (distinctOwners.Length > 1 && !IsFrameworkMarkerType(serviceType))
            {
                throw FurionPluginOperationException.CrossPluginAmbiguous(serviceType, distinctOwners);
            }

            for (var index = distinctOwners.Length - 1; index >= 0; index--)
            {
                if (TryGetService(resolveOwner(distinctOwners[index]), serviceType) is { } service)
                {
                    return service;
                }
            }

            return null;
        }

        /// <summary>
        /// 从归属容器取服务
        /// </summary>
        /// <remarks>
        /// 归属容器已释放时按没有对应服务处理，不抛异常。
        /// </remarks>
        /// <param name="owner">归属插件容器</param>
        /// <param name="serviceType">服务类型</param>
        /// <returns>服务实例，容器已释放或没有对应服务时为空</returns>
        private static object? TryGetService(IServiceProvider owner, Type serviceType)
        {
            try
            {
                return owner.GetService(serviceType);
            }
            catch (ObjectDisposedException)
            {
                return null;
            }
        }

        /// <summary>
        /// 从归属容器取全部服务
        /// </summary>
        /// <param name="owner">归属插件容器</param>
        /// <param name="serviceType">服务类型</param>
        /// <returns>服务实例清单，容器已释放时为空清单</returns>
        private static IEnumerable<object> TryGetServices(IServiceProvider owner, Type serviceType)
        {
            try
            {
                return [.. owner.GetServices(serviceType).OfType<object>()];
            }
            catch (ObjectDisposedException)
            {
                return [];
            }
        }

        /// <summary>
        /// 解析服务的全部实例
        /// </summary>
        /// <param name="serviceType">服务类型</param>
        /// <returns>各归属插件解析出的非空实例，按归属登记顺序</returns>
        public IEnumerable<object> GetServices(Type serviceType)
        {
            var pluginIds = ownersOf(serviceType);
            if (pluginIds is null)
            {
                yield break;
            }

            foreach (var pluginId in pluginIds)
            {
                foreach (var service in TryGetServices(resolveOwner(pluginId), serviceType))
                {
                    yield return service;
                }
            }
        }
    }

    /// <summary>
    /// 构建单个插件的自有容器
    /// </summary>
    /// <remarks>
    /// 其他插件的桥接贡献对插件视图不可见。
    /// 从根容器解析作用域服务会立即失败。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptors">插件的注册描述符</param>
    /// <returns>插件自有容器</returns>
    private IServiceProvider BuildPlugin(string pluginId, List<ServiceDescriptor> descriptors)
    {
        var services = new ServiceCollection();
        var hostSingletonTypes = RegisterHostFallbacks(services, pluginId);
        services.AddTransient(typeof(ILogger<>), typeof(Logger<>));

        foreach (var descriptor in descriptors)
        {
            if (ShouldKeepHostSingleton(descriptor, hostSingletonTypes))
            {
                continue;
            }

            if (descriptor.ServiceType.ContainsGenericParameters)
            {
                services.Add(descriptor);
                continue;
            }

            if (descriptor.IsKeyedService)
            {
                AddKeyed(services, pluginId, descriptor);
            }
            else if (descriptor.ImplementationType is { } implementationType)
            {
                if (RequiresActivationView(implementationType))
                {
                    var viewSubject = implementationType.FullName ?? descriptor.ServiceType.Name;
                    services.Add(ServiceDescriptor.Describe(descriptor.ServiceType,
                        current => FurionPluginWatchdog.GuardActivation(
                            () => ActivatorUtilities.CreateInstance(ActivationView(pluginId, current, descriptor.Lifetime), implementationType),
                            pluginId, FurionDefaults.WatchdogActivationPhase, viewSubject, Logger),
                        descriptor.Lifetime));
                }
                else
                {
                    services.Add(descriptor);
                }
            }
            else if (descriptor.ImplementationFactory is { } implementationFactory)
            {
                var subject = descriptor.ServiceType.FullName ?? descriptor.ServiceType.Name;
                services.Add(ServiceDescriptor.Describe(descriptor.ServiceType,
                    current => FurionPluginWatchdog.GuardActivation(
                        () => InvokeFactory(pluginId, descriptor.ServiceType, () => implementationFactory(ActivationView(pluginId, current, descriptor.Lifetime))),
                        pluginId, FurionDefaults.WatchdogActivationPhase, subject, Logger),
                    descriptor.Lifetime));
            }
            else
            {
                services.Add(descriptor);
            }
        }

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = true });
    }

    /// <summary>
    /// 登记宿主服务回退
    /// </summary>
    /// <param name="services">插件容器服务集合</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>已由宿主单例提供服务的类型集合</returns>
    private HashSet<Type> RegisterHostFallbacks(IServiceCollection services, string pluginId)
    {
        var hostSingletonTypes = new HashSet<Type>();
        var grantHostPlatformServices = _hostPlatformGrants.ContainsKey(pluginId);
        var grantPluginAdministration = _pluginAdministrationGrants.ContainsKey(pluginId);
        var administrationBoundary = _root.GetService<FurionPluginAdministrationBoundary>();

        foreach (var fallback in EnumerateHostFallbacks())
        {
            var serviceType = fallback.ServiceType;
            if (TryCreateHostSingletonSupply(pluginId, fallback, grantHostPlatformServices, grantPluginAdministration, administrationBoundary) is { } hostInstance)
            {
                hostSingletonTypes.Add(serviceType);
                services.Add(ServiceDescriptor.Singleton(serviceType, hostInstance));
                continue;
            }

            services.Add(ServiceDescriptor.Transient(serviceType,
                current => ResolveHostFallback(pluginId, current, serviceType, fallback.Lifetime)!));
        }

        foreach (var ambientServiceType in FurionPluginServiceScope.AmbientHostServiceTypes)
        {
            services.Add(ServiceDescriptor.Transient(ambientServiceType,
                current => ResolveHostFallback(pluginId, current, ambientServiceType, ServiceLifetime.Scoped)!));
        }

        if (_hostLifetimes?.IsScoped(typeof(ILoggerFactory)) == true)
        {
            services.Add(ServiceDescriptor.Transient(typeof(ILoggerFactory),
                current => ResolveHostFallback(pluginId, current, typeof(ILoggerFactory), ServiceLifetime.Scoped)!));
        }
        else if (_root.GetService<ILoggerFactory>() is { } hostLoggerFactory)
        {
            services.AddSingleton(hostLoggerFactory);
        }

        return hostSingletonTypes;
    }

    /// <summary>
    /// 判断插件登记是否让位于宿主单例服务
    /// </summary>
    /// <param name="descriptor">插件服务登记</param>
    /// <param name="hostSingletonTypes">已由宿主单例提供服务的类型集合</param>
    /// <returns>由宿主单例提供时返回真</returns>
    private static bool ShouldKeepHostSingleton(ServiceDescriptor descriptor, HashSet<Type> hostSingletonTypes)
    {
        if (descriptor.IsKeyedService
            || descriptor.ServiceType.ContainsGenericParameters
            || !hostSingletonTypes.Contains(descriptor.ServiceType))
        {
            return false;
        }

        var implementationAssembly = ResolveImplementationAssembly(descriptor);
        return implementationAssembly == descriptor.ServiceType.Assembly;
    }

    /// <summary>
    /// 读取服务实现的程序集
    /// </summary>
    /// <param name="descriptor">插件服务登记</param>
    /// <returns>实现程序集，无法判定时为空</returns>
    private static Assembly? ResolveImplementationAssembly(ServiceDescriptor descriptor)
    {
        if (descriptor.ImplementationType is { } implementationType)
        {
            return implementationType.Assembly;
        }

        if (descriptor.ImplementationFactory is { } implementationFactory)
        {
            return implementationFactory.Method.DeclaringType?.Assembly;
        }

        return descriptor.ImplementationInstance?.GetType().Assembly;
    }

    /// <summary>
    /// 尝试创建宿主单例的实例供给
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="fallback">宿主服务登记</param>
    /// <param name="grantHostPlatformServices">是否放开宿主服务回退</param>
    /// <param name="grantPluginAdministration">是否放开插件管理面</param>
    /// <param name="administrationBoundary">管理面边界，为空时不判定</param>
    /// <returns>宿主实例，不供给时为空</returns>
    private object? TryCreateHostSingletonSupply(string pluginId, ServiceDescriptor fallback, bool grantHostPlatformServices,
        bool grantPluginAdministration, FurionPluginAdministrationBoundary? administrationBoundary)
    {
        if (fallback.Lifetime != ServiceLifetime.Singleton
            || !FurionPluginServiceScope.AllowsHostFallback(fallback.ServiceType, grantHostPlatformServices, grantPluginAdministration)
            || (!grantPluginAdministration && administrationBoundary?.IsProtectedFor(pluginId, fallback.ServiceType) == true))
        {
            return null;
        }

        object? instance;
        try
        {
            instance = _root.GetService(fallback.ServiceType);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogDebug(exception, "Resolving host singleton {ServiceType} for the plugin container failed; it stays on demand.", fallback.ServiceType);
            return null;
        }

        return instance is IHostApplicationLifetime lifetime ? new FurionPluginHostLifetimeView(lifetime, pluginId) : instance;
    }

    /// <summary>
    /// 判断实现类型是否需要受限激活视图
    /// </summary>
    /// <remarks>
    /// 构造函数注入 <see cref="IServiceProvider" /> 时
    /// 使用插件受限视图。
    /// </remarks>
    /// <param name="implementationType">实现类型</param>
    /// <returns>需要受限视图时为真</returns>
    private static bool RequiresActivationView(Type implementationType)
    {
        foreach (var constructor in implementationType.GetConstructors())
        {
            foreach (var parameter in constructor.GetParameters())
            {
                if (parameter.ParameterType == typeof(IServiceProvider))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 枚举要回退到宿主的服务登记
    /// </summary>
    /// <remarks>
    /// 同类服务取宿主最后一次登记，开放泛型与键控登记不在此列。
    /// </remarks>
    /// <returns>宿主服务登记</returns>
    private IEnumerable<ServiceDescriptor> EnumerateHostFallbacks()
    {
        if (_hostLifetimes is not { } lifetimes)
        {
            yield break;
        }

        var seen = new Dictionary<Type, ServiceDescriptor>();
        foreach (var descriptor in lifetimes.SnapshotDescriptors())
        {
            var serviceType = descriptor.ServiceType;
            if (descriptor.IsKeyedService
                || serviceType.ContainsGenericParameters
                || serviceType == typeof(IServiceProvider)
                || serviceType == typeof(IServiceScopeFactory)
                || serviceType == typeof(IServiceProviderIsService)
                || serviceType == typeof(IServiceProviderIsKeyedService)
                || serviceType == typeof(IHostedService)
                || serviceType == typeof(IHostedLifecycleService)
                || serviceType == typeof(ILoggerFactory)
                || serviceType == typeof(ILoggerProvider)
                || serviceType == typeof(ILogger)
                || (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(ILogger<>))
                || (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)))
            {
                continue;
            }

            seen[serviceType] = descriptor;
        }

        foreach (var descriptor in seen.Values)
        {
            yield return descriptor;
        }
    }

    /// <summary>
    /// 从宿主回退服务，保持宿主作用域与受限视图规则
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="current">DI 引擎按当前解析作用域传入的服务提供者</param>
    /// <param name="serviceType">服务类型</param>
    /// <param name="lifetime">宿主登记的生存期</param>
    /// <returns>宿主服务实例</returns>
    /// <exception cref="FurionPluginOperationException">宿主作用域服务在不允许的作用域被解析时抛出</exception>
    private object? ResolveHostFallback(string pluginId, IServiceProvider current, Type serviceType, ServiceLifetime lifetime)
    {
        var view = CreateHostFallbackView(pluginId, current, lifetime);
        var resolved = view.GetService(serviceType);
        if (resolved is null && IsHostScopedBlocked(current, lifetime, serviceType))
        {
            if (FurionPluginServiceScope.IsAmbientHostService(serviceType))
            {
                return null;
            }

            throw FurionPluginOperationException.ActivationFailed(
                pluginId,
                FurionDefaults.WatchdogActivationPhase,
                serviceType.FullName ?? serviceType.Name,
                new InvalidOperationException($"Host scoped service '{serviceType}' cannot be resolved in this plugin scope."));
        }

        return resolved;
    }

    /// <summary>
    /// 判断宿主作用域服务在当前插件作用域是否被拦截
    /// </summary>
    /// <param name="current">DI 引擎按当前解析作用域传入的服务提供者</param>
    /// <param name="lifetime">宿主登记的生存期</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>被拦截时为真</returns>
    private bool IsHostScopedBlocked(IServiceProvider current, ServiceLifetime lifetime, Type serviceType)
    {
        if (_hostLifetimes is null || !_hostLifetimes.IsScoped(serviceType))
        {
            return false;
        }

        var rootActivation = current is not IServiceScope;
        var isSingleton = lifetime == ServiceLifetime.Singleton;
        var hasRequestHostScope = !rootActivation && !isSingleton && _requestHostServices.Value?.Services is not null;
        return rootActivation || isSingleton || !hasRequestHostScope;
    }

    /// <summary>
    /// 创建只回退宿主的插件视图
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="current">DI 引擎按当前解析作用域传入的服务提供者</param>
    /// <param name="lifetime">宿主登记的生存期</param>
    /// <returns>插件宿主回退视图</returns>
    private IServiceProvider CreateHostFallbackView(string pluginId, IServiceProvider current, ServiceLifetime lifetime)
    {
        var resolver = _root.GetService<FurionCrossPluginResolver>();
        var rootActivation = current is not IServiceScope;
        var isSingleton = lifetime == ServiceLifetime.Singleton;
        var requestHostServices = rootActivation || isSingleton ? null : _requestHostServices.Value?.Services;
        var host = requestHostServices ?? _root;
        var blockHostScoped = (rootActivation || isSingleton || requestHostServices is null) && _hostLifetimes is not null;
        var administrationBoundary = _root.GetService<FurionPluginAdministrationBoundary>();
        return new FurionPluginServiceScope(
            pluginId,
            static () => EmptyServiceProvider.Instance,
            host,
            identityProvider: _root.GetService<IFurionPluginIdentityProvider>(),
            crossPluginResolver: resolver is null ? null : resolver.Resolve,
            grantHostPlatformServices: _hostPlatformGrants.ContainsKey(pluginId),
            grantPluginAdministration: _pluginAdministrationGrants.ContainsKey(pluginId),
            blockHostScopedFallback: blockHostScoped,
            isHostScoped: _hostLifetimes is null ? null : _hostLifetimes.IsScoped,
            crossPluginCanResolve: resolver is null ? null : resolver.CanResolve,
            crossPluginResolveAll: resolver is null ? null : resolver.ResolveAll,
            isProtectedAdministrationContract: administrationBoundary is null ? null : type => administrationBoundary.IsProtectedFor(pluginId, type),
            isPluginOwned: type => _registrationsByType.ContainsKey(type));
    }

    /// <summary>
    /// 空服务提供器
    /// </summary>
    private sealed class EmptyServiceProvider : IServiceProvider
    {
        /// <summary>
        /// 单例
        /// </summary>
        public static readonly EmptyServiceProvider Instance = new();

        /// <inheritdoc />
        public object? GetService(Type serviceType) => null;
    }

    /// <summary>
    /// 当前异步流的插件服务激活栈
    /// </summary>
    private static readonly AsyncLocal<List<ActivationFrame>?> s_activationFrames = new();

    /// <summary>
    /// 调用插件服务工厂
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <param name="factory">服务工厂</param>
    /// <returns>服务实例</returns>
    /// <exception cref="InvalidOperationException">同一服务在自身工厂调用链里再次被解析时抛出</exception>
    private object InvokeFactory(string pluginId, Type serviceType, Func<object> factory)
    {
        var frames = EnterActivation(pluginId, serviceType);
        try
        {
            return factory();
        }
        finally
        {
            ExitActivation(frames);
        }
    }

    /// <summary>
    /// 进入一次插件服务激活
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>当前异步流的激活栈</returns>
    /// <exception cref="InvalidOperationException">同一服务在自身构造链里再次被解析时抛出</exception>
    private List<ActivationFrame> EnterActivation(string pluginId, Type serviceType)
    {
        var frames = s_activationFrames.Value ??= [];
        foreach (var frame in frames)
        {
            if (ReferenceEquals(frame.Registry, this)
                && frame.ServiceType == serviceType
                && string.Equals(frame.PluginId, pluginId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"A circular dependency was detected for service type '{serviceType.FullName ?? serviceType.Name}' of plugin '{pluginId}'. Break the constructor or factory cycle before activation.");
            }
        }

        frames.Add(new ActivationFrame(this, pluginId, serviceType));
        return frames;
    }

    /// <summary>
    /// 退出一次插件服务激活
    /// </summary>
    /// <param name="frames">当前异步流的激活栈</param>
    private static void ExitActivation(List<ActivationFrame> frames) => frames.RemoveAt(frames.Count - 1);

    /// <summary>
    /// 一次插件服务激活的栈帧
    /// </summary>
    /// <param name="Registry">动态服务注册表</param>
    /// <param name="PluginId">归属插件标识</param>
    /// <param name="ServiceType">服务类型</param>
    private readonly record struct ActivationFrame(FurionDynamicServiceRegistry Registry, string PluginId, Type ServiceType);

    /// <summary>
    /// 登记带键服务
    /// </summary>
    /// <param name="services">插件自有服务集合</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptor">带键服务描述</param>
    private void AddKeyed(ServiceCollection services, string pluginId, ServiceDescriptor descriptor)
    {
        if (descriptor.KeyedImplementationFactory is { } keyedFactory)
        {
            var subject = descriptor.ServiceType.FullName ?? descriptor.ServiceType.Name;
            services.Add(ServiceDescriptor.DescribeKeyed(descriptor.ServiceType, descriptor.ServiceKey,
                (current, key) => FurionPluginWatchdog.GuardActivation(
                    () => InvokeFactory(pluginId, descriptor.ServiceType, () => keyedFactory(ActivationView(pluginId, current, descriptor.Lifetime), key)),
                    pluginId, FurionDefaults.WatchdogActivationPhase, subject, Logger),
                descriptor.Lifetime));
        }
        else if (descriptor.KeyedImplementationType is { } keyedType)
        {
            if (RequiresActivationView(keyedType))
            {
                var subject = descriptor.ServiceType.FullName ?? descriptor.ServiceType.Name;
                services.Add(ServiceDescriptor.DescribeKeyed(descriptor.ServiceType, descriptor.ServiceKey,
                    (current, _) => FurionPluginWatchdog.GuardActivation(
                        () => ActivatorUtilities.CreateInstance(ActivationView(pluginId, current, descriptor.Lifetime), keyedType),
                        pluginId, FurionDefaults.WatchdogActivationPhase, subject, Logger),
                    descriptor.Lifetime));
            }
            else
            {
                services.Add(descriptor);
            }
        }
        else
        {
            services.Add(descriptor);
        }
    }

    /// <summary>
    /// 读取插件的根激活受限视图
    /// </summary>
    /// <remarks>
    /// 根激活期禁止从根容器捕获宿主作用域服务。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>插件根激活受限视图</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal IServiceProvider GetRootActivationView(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return ActivationView(pluginId, GetPluginProvider(pluginId), ServiceLifetime.Singleton);
    }

    /// <summary>
    /// 置入本次请求的宿主作用域句柄
    /// </summary>
    /// <remarks>
    /// 作用域存续期间宿主回退面取句柄里的服务提供器，释放后还原。
    /// </remarks>
    /// <param name="handle">本次请求的宿主作用域句柄，为空表示不切换宿主回退面</param>
    /// <returns>还原作用域的句柄，入参为空时返回空</returns>
    internal IDisposable? BeginRequestHostScope(FurionRequestHostHandle? handle) =>
        handle is null ? null : new RequestHostScope(_requestHostServices, handle);

    /// <summary>
    /// 按当前解析作用域包装插件受限激活视图
    /// </summary>
    /// <remarks>
    /// 单例不得捕获宿主作用域服务。
    /// 请求外的插件自建作用域不得捕获宿主作用域服务。
    /// 请求内持有宿主作用域句柄时可以解析宿主作用域服务。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="current">DI 引擎按当前解析作用域传入的服务提供者</param>
    /// <param name="lifetime">本次工厂正在构造的描述符生存期</param>
    /// <returns>插件受限激活视图</returns>
    private IServiceProvider ActivationView(string pluginId, IServiceProvider current, ServiceLifetime lifetime)
    {
        var resolver = _root.GetService<FurionCrossPluginResolver>();
        _pluginProviders.TryGetValue(pluginId, out var pluginRoot);
        var rootActivation = current is not IServiceScope;
        var isSingleton = lifetime == ServiceLifetime.Singleton;
        var requestHostServices = rootActivation || isSingleton ? null : _requestHostServices.Value?.Services;
        var hasRequestHostScope = requestHostServices is not null;
        var host = hasRequestHostScope ? requestHostServices! : _root;
        var administrationBoundary = _root.GetService<FurionPluginAdministrationBoundary>();
        var blocksHostScopedFallback = rootActivation || isSingleton || !hasRequestHostScope;
        var blockHostScoped = blocksHostScopedFallback && _hostLifetimes is not null;
        Func<IServiceProvider> own = isSingleton
            ? () => pluginRoot ?? GetPluginProvider(pluginId)
            : () => current;
        return new FurionPluginServiceScope(
            pluginId,
            own,
            host,
            identityProvider: _root.GetService<IFurionPluginIdentityProvider>(),
            crossPluginResolver: resolver is null ? null : resolver.Resolve,
            grantHostPlatformServices: _hostPlatformGrants.ContainsKey(pluginId),
            grantPluginAdministration: _pluginAdministrationGrants.ContainsKey(pluginId),
            blockHostScopedFallback: blockHostScoped,
            isHostScoped: _hostLifetimes is null ? null : _hostLifetimes.IsScoped,
            crossPluginCanResolve: resolver is null ? null : resolver.CanResolve,
            crossPluginResolveAll: resolver is null ? null : resolver.ResolveAll,
            isProtectedAdministrationContract: administrationBoundary is null ? null : type => administrationBoundary.IsProtectedFor(pluginId, type),
            isPluginOwned: type => _registrationsByType.ContainsKey(type));
    }

    /// <summary>
    /// 限时释放插件自有容器
    /// </summary>
    /// <remarks>
    /// 挂死或抛错只进日志与指标，不阻断注销与其他插件。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="provider">待释放容器，为空或不可释放时跳过</param>
    private void ReleasePluginContainer(string pluginId, IServiceProvider? provider)
    {
        if (provider is null)
        {
            return;
        }

        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, _disposeTimeout, Logger, _timeProvider);
        FurionPluginWatchdog.DisposeResource(provider, call);
    }

    /// <summary>
    /// 逐个限时释放请求创建的插件作用域
    /// </summary>
    /// <remarks>
    /// 单个插件释放挂死或抛错不阻断其余插件与请求收尾。
    /// </remarks>
    /// <param name="requestScopes">按插件标识缓存的请求作用域</param>
    internal async ValueTask DisposeRequestScopesAsync(ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes)
    {
        foreach (var entry in requestScopes.ToArray())
        {
            if (!entry.Value.IsValueCreated)
            {
                continue;
            }

            IServiceScope scope;
            try
            {
                scope = entry.Value.Value;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.LogWarning(ex, "The request scope of plugin {PluginId} could not be resolved and is skipped during request disposal.", entry.Key);
                continue;
            }

            var call = new FurionPluginGuardCall(entry.Key, FurionDefaults.WatchdogDisposePhase, s_requestDisposeTimeout, Logger, _timeProvider);
            await FurionPluginWatchdog.DisposeResourceAsync(scope, call).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 同步逐个限时释放请求创建的插件作用域
    /// </summary>
    /// <param name="requestScopes">按插件标识缓存的请求作用域</param>
    internal void DisposeRequestScopes(ConcurrentDictionary<string, Lazy<IServiceScope>> requestScopes)
    {
        foreach (var entry in requestScopes.ToArray())
        {
            if (!entry.Value.IsValueCreated)
            {
                continue;
            }

            IServiceScope scope;
            try
            {
                scope = entry.Value.Value;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.LogWarning(ex, "The request scope of plugin {PluginId} could not be resolved and is skipped during request disposal.", entry.Key);
                continue;
            }

            var call = new FurionPluginGuardCall(entry.Key, FurionDefaults.WatchdogDisposePhase, s_requestDisposeTimeout, Logger, _timeProvider);
            FurionPluginWatchdog.DisposeResource(scope, call);
        }
    }

    /// <summary>
    /// 请求宿主作用域句柄的置入与还原
    /// </summary>
    private sealed class RequestHostScope : IDisposable
    {
        /// <summary>
        /// 宿主作用域句柄的异步本地存储
        /// </summary>
        private readonly AsyncLocal<FurionRequestHostHandle?> _ambient;

        /// <summary>
        /// 置入前的值
        /// </summary>
        private readonly FurionRequestHostHandle? _previous;

        /// <summary>
        /// 是否已释放
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// 置入本次请求的宿主作用域句柄
        /// </summary>
        /// <param name="ambient">宿主作用域句柄的异步本地存储</param>
        /// <param name="handle">本次请求的宿主作用域句柄</param>
        public RequestHostScope(AsyncLocal<FurionRequestHostHandle?> ambient, FurionRequestHostHandle handle)
        {
            _ambient = ambient;
            _previous = ambient.Value;
            ambient.Value = handle;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _ambient.Value = _previous;
        }
    }

    /// <summary>
    /// 服务类型的动态登记视图
    /// </summary>
    /// <param name="Entries">按登记顺序排列的归属插件标识与生存期</param>
    private sealed record FurionDynamicRegistrations(ImmutableList<(string PluginId, ServiceLifetime Lifetime)> Entries)
    {
        /// <summary>
        /// 归属插件标识，按登记顺序去重
        /// </summary>
        public string[] Owners => _owners.Value;

        /// <summary>
        /// 归属清单的延迟初始化
        /// </summary>
        private readonly Lazy<string[]> _owners = new(() => BuildOwners(Entries));

        /// <summary>
        /// 最后一次登记的生存期
        /// </summary>
        public ServiceLifetime Lifetime { get; } = Entries[^1].Lifetime;

        /// <summary>
        /// 取首个非单例登记的生存期
        /// </summary>
        /// <param name="lifetime">首个非单例登记的生存期</param>
        /// <returns>存在非单例登记时为真</returns>
        public bool TryGetFirstNonSingleton(out ServiceLifetime lifetime)
        {
            foreach (var (_, registered) in Entries)
            {
                if (registered != ServiceLifetime.Singleton)
                {
                    lifetime = registered;
                    return true;
                }
            }

            lifetime = default;
            return false;
        }

        /// <summary>
        /// 按登记顺序生成去重归属插件清单
        /// </summary>
        /// <param name="entries">登记项</param>
        /// <returns>归属插件标识清单</returns>
        private static string[] BuildOwners(ImmutableList<(string PluginId, ServiceLifetime Lifetime)> entries)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var owners = new List<string>(entries.Count);
            foreach (var (pluginId, _) in entries)
            {
                if (seen.Add(pluginId))
                {
                    owners.Add(pluginId);
                }
            }

            return [.. owners];
        }
    }
}
