// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Plugins.Scope;

/// <summary>
/// 登记插件运行时服务的注册表
/// </summary>
/// <remarks>
/// 每个插件一套自有容器，插件视图只看到自己的注册、已授权的契约和宿主框架面。
/// 移除以插件为单位，不影响其他存活插件。
/// </remarks>
internal sealed partial class FurionDynamicServiceRegistry : IServiceProvider
{
    /// <summary>
    /// 注册清单同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 按插件归属登记的注册清单
    /// </summary>
    private readonly ConcurrentDictionary<string, List<ServiceDescriptor>> _registrationsByPlugin = new(StringComparer.Ordinal);

    /// <summary>
    /// 服务类型到登记项的有序视图
    /// </summary>
    private readonly ConcurrentDictionary<Type, FurionDynamicRegistrations> _registrationsByType = new();

    /// <summary>
    /// 自有容器待重建的插件集合
    /// </summary>
    private readonly HashSet<string> _dirtyPlugins = new(StringComparer.Ordinal);

    /// <summary>
    /// 宿主侧全局桥接容器
    /// </summary>
    private volatile FurionDynamicBridge _provider;

    /// <summary>
    /// 服务类型到动态登记数的增量索引
    /// </summary>
    private readonly ConcurrentDictionary<Type, int> _dynamicTypeCounts = new();

    /// <summary>
    /// 插件自有容器已变更标记
    /// </summary>
    private volatile bool _dirty;

    /// <summary>
    /// 全局桥接容器待重建标记
    /// </summary>
    private volatile bool _bridgeDirty;

    /// <summary>
    /// 分插件自有容器
    /// </summary>
    /// <remarks>
    /// 其他插件卸载不影响存活插件的容器和单例。
    /// </remarks>
    private readonly ConcurrentDictionary<string, IServiceProvider> _pluginProviders = new(StringComparer.Ordinal);

    /// <summary>
    /// 被新代际替换的旧容器
    /// </summary>
    /// <remarks>
    /// 旧容器留到插件卸载时释放，在途请求作用域照常可用。
    /// </remarks>
    private readonly ConcurrentDictionary<string, ConcurrentQueue<IServiceProvider>> _retiredProviders = new(StringComparer.Ordinal);

    /// <summary>
    /// 隔离态插件保留的自有容器
    /// </summary>
    /// <remarks>
    /// 容器留到显式释放或卸载时回收。
    /// </remarks>
    private readonly ConcurrentDictionary<string, IServiceProvider> _quarantinedProviders = new(StringComparer.Ordinal);

    /// <summary>
    /// 已封存插件集合
    /// </summary>
    /// <remarks>
    /// 激活完成后封存，封存后注册与注销快速失败，卸载时解封。
    /// </remarks>
    private readonly ConcurrentDictionary<string, byte> _sealed = new(StringComparer.Ordinal);

    /// <summary>
    /// 已获准访问宿主平台服务的前端插件集合
    /// </summary>
    private readonly ConcurrentDictionary<string, byte> _hostPlatformGrants = new(StringComparer.Ordinal);

    /// <summary>
    /// 获准访问插件管理面的管理控制台插件集合
    /// </summary>
    private readonly ConcurrentDictionary<string, byte> _pluginAdministrationGrants = new(StringComparer.Ordinal);

    /// <summary>
    /// 按消费方隔离的注册清单
    /// </summary>
    private readonly List<(string PluginId, FurionPerConsumerRegistration Registration)> _perConsumer = [];

    /// <summary>
    /// 按消费方隔离的单例缓存
    /// </summary>
    private readonly ConcurrentDictionary<(string Owner, string Consumer, Type Service), object> _perConsumerSingletons = new();

    /// <summary>
    /// 按消费方隔离的当前索引快照
    /// </summary>
    /// <remarks>
    /// 读取方一次读取即拿到同源的两张表。
    /// </remarks>
    private volatile PerConsumerSnapshot _perConsumerView = PerConsumerSnapshot.Empty;

    /// <summary>
    /// 按消费方隔离的索引快照
    /// </summary>
    /// <param name="Owners">服务到提供方的索引</param>
    /// <param name="Index">服务与提供方到注册描述的索引</param>
    private sealed record PerConsumerSnapshot(
        Dictionary<Type, List<string>> Owners,
        Dictionary<(Type ServiceType, string Owner), FurionPerConsumerRegistration> Index)
    {
        /// <summary>
        /// 空快照
        /// </summary>
        public static PerConsumerSnapshot Empty { get; } = new([], []);
    }

    /// <summary>
    /// 零注册插件共用的空容器
    /// </summary>
    private static readonly IServiceProvider s_emptyProvider = new ServiceCollection().BuildServiceProvider();

    /// <summary>
    /// 宿主面管线服务哨兵类型
    /// </summary>
    /// <remarks>
    /// 硬拒绝清单取自 <see cref="FurionHostSurfaceBoundary.RejectedServiceTypes"/>。
    /// 命中即按稳定错误码拒绝，告警类型不拦。
    /// </remarks>
    internal static IReadOnlyList<Type> HostPipelineServiceSentinels => FurionHostSurfaceBoundary.RejectedServiceTypes;

    /// <summary>
    /// 宿主根容器
    /// </summary>
    private readonly IServiceProvider _root;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionDynamicServiceRegistry>? _logger;

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 插件容器释放限时
    /// </summary>
    private readonly TimeSpan _disposeTimeout;

    /// <summary>
    /// 宿主解析动态服务时的构造限时，取插件启动限时
    /// </summary>
    private readonly TimeSpan _activationTimeout;

    /// <summary>
    /// 已通过限时激活的服务类型到桥接容器的映射
    /// </summary>
    /// <remarks>
    /// 命中同一容器时跳过限时保护。
    /// 容器重建后引用不同，回到限时保护。
    /// </remarks>
    private readonly ConcurrentDictionary<Type, FurionDynamicBridge> _activationChecked = new();

    /// <summary>
    /// 单个请求作用域释放限时
    /// </summary>
    private static readonly TimeSpan s_requestDisposeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 宿主服务生存期索引
    /// </summary>
    private readonly FurionHostServiceLifetimes? _hostLifetimes;

    /// <summary>
    /// 当前请求的宿主作用域句柄
    /// </summary>
    /// <remarks>
    /// 句柄在请求结束时清空，线程执行上下文留住句柄也不会钉住请求作用域。
    /// </remarks>
    private readonly AsyncLocal<FurionRequestHostHandle?> _requestHostServices = new();

    /// <summary>
    /// 初始化运行时动态服务注册表
    /// </summary>
    /// <param name="root">宿主根容器</param>
    /// <param name="logger">日志记录器，默认空，为空时降级为空记录器</param>
    /// <param name="timeProvider">时间提供器，默认空，为空时使用系统时钟</param>
    /// <param name="options">大脑配置，默认空，为空时使用默认释放限时</param>
    /// <param name="hostLifetimes">宿主服务生存期索引，默认空，不拦截宿主作用域回退</param>
    /// <exception cref="ArgumentNullException">宿主根容器为空时抛出</exception>
    public FurionDynamicServiceRegistry(IServiceProvider root, ILogger<FurionDynamicServiceRegistry>? logger = null, TimeProvider? timeProvider = null, FurionOptions? options = null, FurionHostServiceLifetimes? hostLifetimes = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        _root = root;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        var effectiveOptions = options ?? new FurionOptions();
        _disposeTimeout = effectiveOptions.PluginHost.ShutdownTimeout;
        _activationTimeout = effectiveOptions.PluginHost.StartupTimeout;
        _hostLifetimes = hostLifetimes;
        _provider = RebuildGlobalBridge();
    }

    /// <summary>
    /// 日志记录器，未注入时降级为空记录器
    /// </summary>
    private ILogger Logger => _logger ?? (ILogger)NullLogger<FurionDynamicServiceRegistry>.Instance;

    /// <summary>
    /// 登记插件服务
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptor">服务描述</param>
    /// <exception cref="ArgumentNullException">插件标识或服务描述为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件已封存或服务命中管线哨兵时抛出</exception>
    public void Register(string pluginId, ServiceDescriptor descriptor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(descriptor);
        lock (_sync)
        {
            if (_sealed.ContainsKey(pluginId))
            {
                throw FurionPluginOperationException.RuntimeRegistrationClosed(pluginId);
            }

            RejectHostPipelineService(pluginId, descriptor);
            if (!_registrationsByPlugin.TryGetValue(pluginId, out var descriptors))
            {
                descriptors = [];
                _registrationsByPlugin[pluginId] = descriptors;
            }

            descriptors.Add(descriptor);
            TrackDynamicType(descriptor.ServiceType);
            IndexRegistration(pluginId, descriptor);
            _dirtyPlugins.Add(pluginId);
            _dirty = true;
            _bridgeDirty = true;
        }
    }

    /// <summary>
    /// 登记按消费方隔离的服务
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="registration">按消费方隔离的注册说明</param>
    /// <exception cref="ArgumentNullException">插件标识或注册说明为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件已封存时抛出</exception>
    public void Register(string pluginId, FurionPerConsumerRegistration registration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(registration);
        lock (_sync)
        {
            if (_sealed.ContainsKey(pluginId))
            {
                throw FurionPluginOperationException.RuntimeRegistrationClosed(pluginId);
            }

            _perConsumer.Add((pluginId, registration));
            RebuildPerConsumerIndex();
        }
    }

    /// <summary>
    /// 拒绝插件注册宿主面管线服务
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptor">服务描述</param>
    /// <exception cref="FurionPluginOperationException">服务类型命中宿主面管线哨兵时抛出</exception>
    private static void RejectHostPipelineService(string pluginId, ServiceDescriptor descriptor)
    {
        if (FurionHostSurfaceBoundary.IsRejectedRuntime(descriptor.ServiceType))
        {
            throw FurionPluginOperationException.HostPipelineServiceForbidden(pluginId, descriptor.ServiceType);
        }
    }

    /// <summary>
    /// 重建按消费方隔离的服务到提供方索引
    /// </summary>
    /// <remarks>
    /// 调用前需持有同步锁。
    /// </remarks>
    private void RebuildPerConsumerIndex()
    {
        var owners = new Dictionary<Type, List<string>>();
        var index = new Dictionary<(Type ServiceType, string Owner), FurionPerConsumerRegistration>();
        foreach (var (pluginId, registration) in _perConsumer)
        {
            index[(registration.ServiceType, pluginId)] = registration;
            if (!owners.TryGetValue(registration.ServiceType, out var list))
            {
                list = [];
                owners.Add(registration.ServiceType, list);
            }

            if (!list.Contains(pluginId))
            {
                list.Add(pluginId);
            }
        }

        _perConsumerView = new PerConsumerSnapshot(owners, index);
    }

    /// <summary>
    /// 封存插件的运行时注册
    /// </summary>
    /// <remarks>
    /// 封存后注册与注销按稳定错误码快速失败，可重复调用。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Seal(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            _ = _sealed.TryAdd(pluginId, 0);
        }
    }

    /// <summary>
    /// 判定插件注册面是否已封存
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>激活完成已封存时为真</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public bool IsSealed(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return _sealed.ContainsKey(pluginId);
    }

    /// <summary>
    /// 授予或撤销宿主平台服务访问权
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="granted">是否授予访问，根前端与管理控制台传真</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void SetHostPlatformAccess(string pluginId, bool granted)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (granted)
        {
            _hostPlatformGrants.TryAdd(pluginId, 0);
        }
        else
        {
            _hostPlatformGrants.TryRemove(pluginId, out _);
        }
    }

    /// <summary>
    /// 授予或撤销插件管理面访问权
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="granted">是否授予访问，只对管理控制台传真</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void SetPluginAdministrationAccess(string pluginId, bool granted)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (granted)
        {
            _pluginAdministrationGrants.TryAdd(pluginId, 0);
        }
        else
        {
            _pluginAdministrationGrants.TryRemove(pluginId, out _);
        }
    }

    /// <summary>
    /// 移除插件登记的单个服务
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="descriptor">待移除的服务描述</param>
    /// <exception cref="ArgumentNullException">插件标识或服务描述为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件已封存时抛出</exception>
    public void Unregister(string pluginId, ServiceDescriptor descriptor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(descriptor);
        if (_sealed.ContainsKey(pluginId))
        {
            throw FurionPluginOperationException.RuntimeRegistrationClosed(pluginId);
        }

        List<object>? detachedPerConsumer = null;
        lock (_sync)
        {
            if (!_registrationsByPlugin.TryGetValue(pluginId, out var descriptors))
            {
                return;
            }

            var index = descriptors.FindIndex(entry => ReferenceEquals(entry, descriptor));
            if (index < 0)
            {
                return;
            }

            descriptors.RemoveAt(index);
            if (descriptors.Count == 0)
            {
                _registrationsByPlugin.TryRemove(pluginId, out _);
            }

            UntrackDynamicType(descriptor.ServiceType);
            UnindexRegistration(pluginId, descriptor);
            _dirtyPlugins.Add(pluginId);
            _dirty = true;
            _bridgeDirty = true;
            detachedPerConsumer = DetachPerConsumerSingletons(pluginId, [descriptor.ServiceType]);
        }

        DisposePerConsumerInstances(detachedPerConsumer, pluginId);
    }

    /// <summary>
    /// 移除一个按消费方隔离的服务注册
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="registration">按消费方隔离的注册说明</param>
    /// <exception cref="ArgumentNullException">插件标识或注册说明为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件已封存时抛出</exception>
    public void Unregister(string pluginId, FurionPerConsumerRegistration registration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(registration);
        if (_sealed.ContainsKey(pluginId))
        {
            throw FurionPluginOperationException.RuntimeRegistrationClosed(pluginId);
        }

        List<object>? detachedPerConsumer;
        lock (_sync)
        {
            var perConsumerIndex = _perConsumer.FindIndex(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal) && ReferenceEquals(entry.Registration, registration));
            if (perConsumerIndex < 0)
            {
                return;
            }

            _perConsumer.RemoveAt(perConsumerIndex);
            RebuildPerConsumerIndex();
            detachedPerConsumer = DetachPerConsumerSingletons(pluginId, [registration.ServiceType]);
        }

        DisposePerConsumerInstances(detachedPerConsumer, pluginId);
    }

    /// <summary>
    /// 移除插件的全部注册
    /// </summary>
    /// <remarks>
    /// 只释放对应插件的容器与按消费方隔离的单例，不影响其他存活插件。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>是否实际移除</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public bool RemovePlugin(string pluginId) => RemovePluginCore(pluginId, releaseResources: true, out _);

    /// <summary>
    /// 隔离插件的全部注册但保留自有容器
    /// </summary>
    /// <remarks>
    /// 保留的容器等显式释放或卸载时回收。
    /// 按消费方隔离的单例当场限时释放，已摘除的实例不再重复释放。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>是否实际移除</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public bool Quarantine(string pluginId) => RemovePluginCore(pluginId, releaseResources: false, out _);

    /// <summary>
    /// 隔离插件注册并返回被隔离的自有容器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被隔离的自有容器，无容器时为空</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal IServiceProvider? QuarantineAndCapture(string pluginId)
    {
        _ = RemovePluginCore(pluginId, releaseResources: false, out var quarantinedProvider);
        return quarantinedProvider;
    }

    /// <summary>
    /// 释放指定代际被隔离的插件容器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="expectedProvider">要释放的容器</param>
    /// <returns>释放成功为真，容器不匹配或已释放为假</returns>
    /// <exception cref="ArgumentNullException">插件标识或要释放的容器为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal bool TryReleaseQuarantinedProvider(string pluginId, IServiceProvider expectedProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(expectedProvider);
        lock (_sync)
        {
            if (!_quarantinedProviders.TryGetValue(pluginId, out var current)
                || !ReferenceEquals(current, expectedProvider))
            {
                return false;
            }

            if (!_quarantinedProviders.TryRemove(new KeyValuePair<string, IServiceProvider>(pluginId, expectedProvider)))
            {
                return false;
            }
        }

        ReleasePluginContainer(pluginId, expectedProvider);
        return true;
    }

    /// <summary>
    /// 释放插件名下已退役的容器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal void ReleaseRetiredProvidersOnly(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ReleaseRetiredProviders(pluginId);
    }

    /// <summary>
    /// 移除插件的全部注册并按需释放资源
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="releaseResources">是否释放自有容器，按消费方实例总是释放</param>
    /// <param name="quarantinedProvider">被隔离的自有容器，未隔离时为空</param>
    /// <returns>是否实际移除</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    private bool RemovePluginCore(string pluginId, bool releaseResources, out IServiceProvider? quarantinedProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        IServiceProvider? ownedToRelease = null;
        quarantinedProvider = null;
        IServiceProvider? supersededQuarantined = null;
        List<object>? perConsumerInstances = null;
        bool removed;
        lock (_sync)
        {
            var indexedRemoved = _registrationsByPlugin.TryRemove(pluginId, out var descriptors);
            if (indexedRemoved)
            {
                foreach (var descriptor in descriptors!)
                {
                    UntrackDynamicType(descriptor.ServiceType);
                    UnindexRegistration(pluginId, descriptor);
                }
            }

            removed = indexedRemoved;
            var perConsumerRemoved = _perConsumer.RemoveAll(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)) > 0;
            removed |= perConsumerRemoved;
            if (perConsumerRemoved)
            {
                RebuildPerConsumerIndex();
            }

            _sealed.TryRemove(pluginId, out _);
            _hostPlatformGrants.TryRemove(pluginId, out _);
            _pluginAdministrationGrants.TryRemove(pluginId, out _);
            _dirtyPlugins.Remove(pluginId);
            _pluginProviders.TryRemove(pluginId, out ownedToRelease);

            foreach (var key in _perConsumerSingletons.Keys.Where(key => string.Equals(key.Owner, pluginId, StringComparison.Ordinal) || string.Equals(key.Consumer, pluginId, StringComparison.Ordinal)).ToArray())
            {
                if (_perConsumerSingletons.TryRemove(key, out var instance))
                {
                    perConsumerInstances ??= [];
                    perConsumerInstances.Add(instance);
                }
            }

            if (removed)
            {
                _bridgeDirty = true;
            }
        }

        if (removed)
        {
            EnsureBuilt();
        }

        if (!releaseResources)
        {
            if (ownedToRelease is not null)
            {
                _quarantinedProviders.TryRemove(pluginId, out supersededQuarantined);
                _quarantinedProviders[pluginId] = ownedToRelease;
                quarantinedProvider = ownedToRelease;
            }

            if (supersededQuarantined is not null)
            {
                ReleasePluginContainer(pluginId, supersededQuarantined);
            }

            DisposePerConsumerInstances(perConsumerInstances, pluginId);

            return removed;
        }

        if (_quarantinedProviders.TryRemove(pluginId, out var staleQuarantined))
        {
            ReleasePluginContainer(pluginId, staleQuarantined);
        }

        ReleaseRetiredProviders(pluginId);
        ReleasePluginContainer(pluginId, ownedToRelease);
        DisposePerConsumerInstances(perConsumerInstances, pluginId);

        return removed;
    }

    /// <summary>
    /// 摘除按消费方隔离实例缓存
    /// </summary>
    /// <remarks>
    /// 调用前需持有同步锁。
    /// </remarks>
    /// <param name="pluginId">提供方或消费方插件标识</param>
    /// <param name="serviceTypes">限定服务类型，为空表示不限</param>
    /// <returns>被摘除的实例清单，无匹配时为空</returns>
    private List<object>? DetachPerConsumerSingletons(string pluginId, IReadOnlyCollection<Type>? serviceTypes)
    {
        List<object>? instances = null;
        foreach (var key in _perConsumerSingletons.Keys)
        {
            if (!string.Equals(key.Owner, pluginId, StringComparison.Ordinal)
                && !string.Equals(key.Consumer, pluginId, StringComparison.Ordinal))
            {
                continue;
            }

            if (serviceTypes is not null && !serviceTypes.Contains(key.Service))
            {
                continue;
            }

            if (_perConsumerSingletons.TryRemove(key, out var instance))
            {
                instances ??= [];
                instances.Add(instance);
            }
        }

        return instances;
    }

    /// <summary>
    /// 限时释放摘除的按消费方隔离实例
    /// </summary>
    /// <param name="instances">待释放实例，为空时跳过</param>
    /// <param name="pluginId">归因插件标识</param>
    private void DisposePerConsumerInstances(List<object>? instances, string pluginId)
    {
        if (instances is null)
        {
            return;
        }

        foreach (var instance in instances)
        {
            var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogDisposePhase, _disposeTimeout, Logger, _timeProvider);
            FurionPluginWatchdog.DisposeResource(instance, call);
        }
    }

    /// <summary>
    /// 统计指定插件仍登记的动态服务数
    /// </summary>
    /// <remarks>
    /// 卸载并注销登记后应为零，供残留诊断读取。
    /// 只统计登记清单，不统计已摘除或隔离的容器。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assemblyFilter">程序集归属谓词，默认空，为空表示不过滤</param>
    /// <returns>仍登记的动态服务数</returns>
    internal int CountPlugin(string pluginId, Func<Assembly, bool>? assemblyFilter = null)
    {
        lock (_sync)
        {
            if (!_registrationsByPlugin.TryGetValue(pluginId, out var descriptors))
            {
                return 0;
            }

            if (assemblyFilter is null)
            {
                return descriptors.Count;
            }

            var count = 0;
            foreach (var descriptor in descriptors)
            {
                if (assemblyFilter(ImplementationAssembly(descriptor)))
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// 取动态服务登记的实现侧程序集
    /// </summary>
    /// <param name="descriptor">服务登记</param>
    /// <returns>实现侧程序集，缺失时退化为服务类型程序集</returns>
    private static Assembly ImplementationAssembly(ServiceDescriptor descriptor) =>
        descriptor.ImplementationType?.Assembly
        ?? descriptor.ImplementationInstance?.GetType().Assembly
        ?? descriptor.ImplementationFactory?.Method.DeclaringType?.Assembly
        ?? descriptor.ServiceType.Assembly;
}
