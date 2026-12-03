// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Immutable;
using Furion.Plugins.Registry;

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
        foreach (var descriptor in descriptors)
        {
            if (descriptor.IsKeyedService)
            {
                AddKeyed(services, pluginId, descriptor);
            }
            else if (descriptor.ImplementationType is { } implementationType)
            {
                if (implementationType.IsGenericTypeDefinition || descriptor.ServiceType.IsGenericTypeDefinition)
                {
                    services.Add(descriptor);
                }
                else
                {
                    var subject = implementationType.FullName ?? descriptor.ServiceType.Name;
                    services.Add(ServiceDescriptor.Describe(descriptor.ServiceType,
                        current => GuardImplementationActivation(() => ActivateInstance(pluginId, descriptor.ServiceType, implementationType, current, descriptor.Lifetime), pluginId, FurionDefaults.WatchdogActivationPhase, subject),
                        descriptor.Lifetime));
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
    /// 当前异步流的插件服务激活栈
    /// </summary>
    private static readonly AsyncLocal<List<ActivationFrame>?> s_activationFrames = new();

    /// <summary>
    /// 创建插件实现类型实例
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <param name="implementationType">实现类型</param>
    /// <param name="current">当前解析作用域的服务提供者</param>
    /// <param name="lifetime">服务生存期</param>
    /// <returns>服务实例</returns>
    /// <exception cref="InvalidOperationException">同一服务在自身构造链里再次被解析时抛出</exception>
    private object ActivateInstance(string pluginId, Type serviceType, Type implementationType, IServiceProvider current, ServiceLifetime lifetime)
    {
        EnsureNoConstructorCycle(pluginId, serviceType);
        var frames = EnterActivation(pluginId, serviceType);
        try
        {
            return ActivatorUtilities.CreateInstance(ActivationView(pluginId, current, lifetime), implementationType);
        }
        finally
        {
            ExitActivation(frames);
        }
    }

    /// <summary>
    /// 在插件边界限时构造一次服务实例
    /// </summary>
    /// <typeparam name="T">构造出的实例类型</typeparam>
    /// <param name="activate">构造回调</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="phase">激活阶段</param>
    /// <param name="subject">被激活的服务契约名</param>
    /// <returns>构造出的实例</returns>
    private T GuardImplementationActivation<T>(Func<T> activate, string pluginId, string phase, string subject)
        => FurionPluginWatchdog.GuardActivation(activate, pluginId, phase, subject, Logger);

    /// <summary>
    /// 检查实现类型构造链的循环依赖
    /// </summary>
    /// <remarks>
    /// 只查非泛型服务类型的实现类型注册，工厂注册跳过。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="serviceType">入口服务类型</param>
    /// <exception cref="InvalidOperationException">实现类型构造链存在循环依赖时抛出</exception>
    private void EnsureNoConstructorCycle(string pluginId, Type serviceType)
    {
        if (serviceType.IsGenericType || !_registrationsByPlugin.TryGetValue(pluginId, out var descriptors))
        {
            return;
        }

        var visiting = new HashSet<Type>();
        Visit(serviceType);

        void Visit(Type current)
        {
            if (!visiting.Add(current))
            {
                throw new InvalidOperationException($"A circular dependency was detected for service type '{current.FullName ?? current.Name}' of plugin '{pluginId}'. Break the constructor or factory cycle before activation.");
            }

            try
            {
                var descriptor = descriptors.LastOrDefault(item => !item.IsKeyedService && item.ServiceType == current);
                if (descriptor?.ImplementationType is not { IsGenericTypeDefinition: false } implementationType)
                {
                    return;
                }

                var constructor = implementationType.GetConstructors()
                    .OrderByDescending(static candidate => candidate.GetParameters().Length)
                    .FirstOrDefault();
                if (constructor is null)
                {
                    return;
                }

                foreach (var parameter in constructor.GetParameters())
                {
                    if (descriptors.Any(item => !item.IsKeyedService && item.ServiceType == parameter.ParameterType))
                    {
                        Visit(parameter.ParameterType);
                    }
                }
            }
            finally
            {
                visiting.Remove(current);
            }
        }
    }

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
            if (keyedType.IsGenericTypeDefinition || descriptor.ServiceType.IsGenericTypeDefinition)
            {
                services.Add(descriptor);
            }
            else
            {
                var subject = keyedType.FullName ?? descriptor.ServiceType.Name;
                services.Add(ServiceDescriptor.DescribeKeyed(descriptor.ServiceType, descriptor.ServiceKey,
                    (current, _) => GuardImplementationActivation(() => ActivateInstance(pluginId, descriptor.ServiceType, keyedType, current, descriptor.Lifetime), pluginId, FurionDefaults.WatchdogActivationPhase, subject),
                    descriptor.Lifetime));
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
            isProtectedAdministrationContract: administrationBoundary is null ? null : type => administrationBoundary.IsProtectedFor(pluginId, type));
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

            var call = new FurionPluginGuardCall(entry.Key, FurionDefaults.WatchdogDisposePhase, s_requestDisposeTimeout, Logger, _timeProvider);
            await FurionPluginWatchdog.DisposeResourceAsync(entry.Value.Value, call).ConfigureAwait(false);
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

            var call = new FurionPluginGuardCall(entry.Key, FurionDefaults.WatchdogDisposePhase, s_requestDisposeTimeout, Logger, _timeProvider);
            FurionPluginWatchdog.DisposeResource(entry.Value.Value, call);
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
