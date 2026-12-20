// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;
using System.Collections;

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件在运行时解析服务时看到的受限视图
/// </summary>
/// <remarks>
/// 插件之间互不串扰，也拿不到大脑内部控制面。
/// 根前端与管理控制台可访问宿主框架服务，管理控制台还能解析其他插件的管理面契约。
/// 插件管理面只对管理控制台开放，新建作用域仍是本视图。
/// </remarks>
/// <param name="pluginId">归属插件标识</param>
/// <param name="own">插件自有服务提供者</param>
/// <param name="host">宿主回退面，只含宿主和框架的基础服务，不含其他插件贡献</param>
/// <param name="identityProvider">身份提供者，只解析本插件身份，默认空</param>
/// <param name="crossPluginResolver">跨插件解析器，默认空，为空时不解析别的插件</param>
/// <param name="grantHostPlatformServices">是否放开宿主服务回退，默认假</param>
/// <param name="grantPluginAdministration">是否放开插件管理面，默认假</param>
/// <param name="blockHostScopedFallback">是否拦截宿主作用域服务回退，默认假</param>
/// <param name="isHostScoped">判断宿主中是否按作用域注册，默认空，为空不拦截</param>
/// <param name="crossPluginCanResolve">判断跨插件是否有提供方的委托，默认空</param>
/// <param name="crossPluginResolveAll">枚举跨插件全部提供方的委托，默认空</param>
/// <param name="isProtectedAdministrationContract">判断管理面契约对当前消费者是否受保护，默认空</param>
/// <param name="hostRequestServices">插件作用域之前的宿主请求服务提供器，默认空</param>
/// <param name="isPluginOwned">判断服务类型是否由本插件登记，默认空</param>
internal sealed class FurionPluginServiceScope(
    string pluginId,
    Func<IServiceProvider> own,
    IServiceProvider host,
    IFurionPluginIdentityProvider? identityProvider = null,
    Func<Type, string, FurionCrossPluginResult?>? crossPluginResolver = null,
    bool grantHostPlatformServices = false,
    bool grantPluginAdministration = false,
    bool blockHostScopedFallback = false,
    Func<Type, bool>? isHostScoped = null,
    Func<Type, bool>? crossPluginCanResolve = null,
    Func<Type, string, IEnumerable<object>>? crossPluginResolveAll = null,
    Func<Type, bool>? isProtectedAdministrationContract = null,
    IServiceProvider? hostRequestServices = null,
    Func<Type, bool>? isPluginOwned = null) : IServiceProvider, IKeyedServiceProvider,
    IServiceProviderIsService, IServiceProviderIsKeyedService
{
    /// <summary>
    /// 随请求生效的宿主环境契约类型
    /// </summary>
    internal static IReadOnlyList<Type> AmbientHostServiceTypes => s_ambientHostServices;

    /// <summary>
    /// 插件作用域之前的宿主请求服务提供器
    /// </summary>
    internal IServiceProvider? HostRequestServices => hostRequestServices;

    /// <summary>
    /// 创建受限视图的作用域工厂
    /// </summary>
    private readonly IServiceScopeFactory _scopeFactory = new FurionPluginScopeFactory(pluginId, own, host,
        identityProvider, crossPluginResolver, grantHostPlatformServices, grantPluginAdministration,
        blockHostScopedFallback, isHostScoped, crossPluginCanResolve, crossPluginResolveAll,
        isProtectedAdministrationContract, isPluginOwned);

    /// <summary>
    /// 判断服务类型是否为受保护的管理面契约
    /// </summary>
    /// <remarks>
    /// 复数解析按元素类型判定，元素类型受保护时结果为真。
    /// 已获管理面授权或未接入管理面边界时不判定。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="includeEnumerableItems">为真时检查 <see cref="IEnumerable{T}"/> 元素类型</param>
    /// <returns>受保护时返回真</returns>
    private bool IsProtectedServiceType(Type serviceType, bool includeEnumerableItems)
    {
        if (grantPluginAdministration || isProtectedAdministrationContract is null)
        {
            return false;
        }

        if (isProtectedAdministrationContract(serviceType))
        {
            return true;
        }

        return includeEnumerableItems && IsEnumerable(serviceType) &&
            isProtectedAdministrationContract(serviceType.GetGenericArguments()[0]);
    }

    /// <summary>
    /// 按受限视图解析服务
    /// </summary>
    /// <remarks>
    /// 选项包装有插件登记配置时读插件容器，否则按回退规则读宿主。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例，各来源都没有且不允许回退宿主时为空</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">跨插件契约非单例或存在多个提供方时抛出</exception>
    public object? GetService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsProtectedServiceType(serviceType, includeEnumerableItems: false))
        {
            return null;
        }

        if (isPluginOwned is not null && !isPluginOwned(serviceType) && IsBlockedHostScoped(serviceType))
        {
            return null;
        }

        if (serviceType == typeof(IServiceProvider) || serviceType == typeof(IServiceProviderIsService) ||
            serviceType == typeof(IServiceProviderIsKeyedService))
        {
            return this;
        }

        if (serviceType == typeof(IServiceScopeFactory))
        {
            return _scopeFactory;
        }

        if (serviceType == typeof(IFurionPluginIdentity))
        {
            return identityProvider?.Get(pluginId);
        }

        if (serviceType.ContainsGenericParameters)
        {
            return null;
        }

        if (IsEnumerable(serviceType))
        {
            return CombineEnumerables(serviceType);
        }

        if (IsFrameworkOptions(serviceType))
        {
            var optionsType = serviceType.GetGenericArguments()[0];
            var getOwn = TryGetOwn();

            if (getOwn is not null && HasOwnOptionsConfiguration(getOwn, optionsType))
            {
                return TryGetService(getOwn, serviceType);
            }

            if (CanFallBack(serviceType) && !IsBlockedHostScoped(serviceType))
            {
                return GuardHostLifetime(host.GetService(serviceType));
            }

            return getOwn is null ? null : GuardHostLifetime(TryGetService(getOwn, serviceType));
        }

        var mine = TryGetService(own(), serviceType);
        if (mine is not null)
        {
            return GuardHostLifetime(mine);
        }

        try
        {
            var cross = crossPluginResolver?.Invoke(serviceType, pluginId);
            if (cross is not null)
            {
                return cross.Instance;
            }
        }
        catch (ObjectDisposedException)
        {
        }

        return CanFallBack(serviceType) && !IsBlockedHostScoped(serviceType)
            ? GuardHostLifetime(host.GetService(serviceType))
            : null;
    }

    /// <summary>
    /// 把宿主生命周期包成只读视图
    /// </summary>
    /// <param name="service">解析到的服务实例</param>
    /// <returns>生命周期只读视图，其他服务原样返回</returns>
    private object? GuardHostLifetime(object? service) =>
        service is IHostApplicationLifetime lifetime ? new FurionPluginHostLifetimeView(lifetime, pluginId) : service;

    /// <summary>
    /// 判断受限视图能否解析服务类型
    /// </summary>
    /// <remarks>
    /// 只查登记，不创建实例，跨插件来源只问解析委托是否有提供方。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>可解析时为真</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public bool IsService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsProtectedServiceType(serviceType, includeEnumerableItems: true))
        {
            return false;
        }

        if (serviceType == typeof(IServiceProvider) || serviceType == typeof(IServiceProviderIsService) ||
            serviceType == typeof(IServiceProviderIsKeyedService) || serviceType == typeof(IServiceScopeFactory))
        {
            return true;
        }

        if (serviceType == typeof(IFurionPluginIdentity))
        {
            return identityProvider is not null;
        }

        var getOwn = TryGetOwn();
        if (IsEnumerable(serviceType))
        {
            return !serviceType.ContainsGenericParameters && CanResolveAnyEnumerable(serviceType, getOwn);
        }

        if (getOwn is not null && IsRegistered(getOwn, serviceType))
        {
            return true;
        }

        if (IsFrameworkOptions(serviceType))
        {
            var optionsType = serviceType.GetGenericArguments()[0];
            var allowHostFallback = CanFallBack(serviceType) && !IsBlockedHostScoped(serviceType);
            if (getOwn is null)
            {
                return allowHostFallback && IsRegistered(host, serviceType);
            }

            return HasOwnOptionsConfiguration(getOwn, optionsType)
                ? IsRegistered(getOwn, serviceType)
                : allowHostFallback
                    ? IsRegistered(host, serviceType)
                    : IsRegistered(getOwn, serviceType);
        }

        if (crossPluginResolver is null || !serviceType.IsInterface)
        {
            return CanFallBack(serviceType) && !IsBlockedHostScoped(serviceType) && IsRegistered(host, serviceType);
        }

        if (crossPluginCanResolve?.Invoke(serviceType) == true)
        {
            return true;
        }

        if (FurionSharedContracts.Contains(serviceType.Assembly.GetName().Name ?? string.Empty))
        {
            return false;
        }

        return CanFallBack(serviceType) && !IsBlockedHostScoped(serviceType) && IsRegistered(host, serviceType);
    }

    /// <summary>
    /// 判断受限视图能否按键解析服务类型
    /// </summary>
    /// <remarks>
    /// 只判定不实例化任何服务。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="serviceKey">服务键</param>
    /// <returns>可解析时为真</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public bool IsKeyedService(Type serviceType, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        try
        {
            if ((own() as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true)
            {
                return true;
            }
        }
        catch (ObjectDisposedException)
        {
        }

        return CanFallBack(serviceType)
               && !IsBlockedHostScoped(serviceType)
               && (host as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true;
    }

    /// <summary>
    /// 判断提供方是否登记了服务类型
    /// </summary>
    /// <param name="provider">服务提供器</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>已登记时为真</returns>
    private static bool IsRegistered(IServiceProvider provider, Type serviceType)
    {
        try
        {
            return provider.GetService<IServiceProviderIsService>()?.IsService(serviceType) == true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>
    /// 读取插件自有容器
    /// </summary>
    /// <returns>插件自有容器</returns>
    /// <exception cref="ObjectDisposedException">插件容器已释放时抛出</exception>
    private IServiceProvider? TryGetOwn() => own();

    /// <summary>
    /// 判断复数服务是否有可提供实例的来源
    /// </summary>
    /// <remarks>
    /// 来源含插件自有登记、受回退约束的宿主登记与跨插件提供方。
    /// 跨插件部分只查登记，不实例化任何提供方服务。
    /// </remarks>
    /// <param name="enumerableType">复数服务类型</param>
    /// <param name="ownProvider">插件自有容器，可为空</param>
    /// <returns>至少一个来源能给出实例时为真</returns>
    private bool CanResolveAnyEnumerable(Type enumerableType, IServiceProvider? ownProvider)
    {
        var itemType = enumerableType.GetGenericArguments()[0];
        if (ownProvider is not null && IsRegistered(ownProvider, itemType))
        {
            return true;
        }

        if (CanFallBack(itemType) && !IsBlockedHostScoped(itemType) && IsRegistered(host, itemType))
        {
            return true;
        }

        return crossPluginResolveAll is not null && crossPluginCanResolve?.Invoke(itemType) == true;
    }

    /// <summary>
    /// 从服务提供器解析服务
    /// </summary>
    /// <param name="provider">服务提供器</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例</returns>
    /// <exception cref="ObjectDisposedException">服务提供器已释放时抛出</exception>
    private static object? TryGetService(IServiceProvider provider, Type serviceType) =>
        provider.GetService(serviceType);

    /// <summary>
    /// 合并插件自有、宿主与跨插件的复数服务
    /// </summary>
    /// <param name="enumerableType">复数服务类型</param>
    /// <returns>插件、宿主、跨插件的实例依次排列为强类型数组</returns>
    private object CombineEnumerables(Type enumerableType)
    {
        var itemType = enumerableType.GetGenericArguments()[0];
        var ownArray = TryGetService(own(), enumerableType) as Array ?? Array.CreateInstance(itemType, 0);
        var hostArray = CanFallBack(itemType) && !IsBlockedHostScoped(itemType)
            ? host.GetService(enumerableType) as Array ?? Array.CreateInstance(itemType, 0)
            : Array.CreateInstance(itemType, 0);
        var crossList = crossPluginResolveAll?.Invoke(itemType, pluginId) is { } resolvedCross
            ? new List<object>(resolvedCross)
            : [];
        if (IsProtectedServiceType(itemType, includeEnumerableItems: false))
        {
            crossList.Clear();
        }

        var crossCount = crossList.Count;

        if (ownArray.Length + hostArray.Length + crossCount == 0)
        {
            return Array.CreateInstance(itemType, 0);
        }

        var merged = Array.CreateInstance(itemType, ownArray.Length + hostArray.Length + crossCount);
        Array.Copy(ownArray, merged, ownArray.Length);
        for (var index = 0; index < hostArray.Length; index++)
        {
            merged.SetValue(GuardHostLifetime(hostArray.GetValue(index)), ownArray.Length + index);
        }

        var offset = ownArray.Length + hostArray.Length;
        foreach (var item in crossList)
        {
            merged.SetValue(item, offset++);
        }

        return merged;
    }

    /// <summary>
    /// 按受限视图解析带键服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="serviceKey">服务键</param>
    /// <returns>服务实例，没有且不允许回退宿主时为空</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public object? GetKeyedService(Type serviceType, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (IsProtectedServiceType(serviceType, includeEnumerableItems: true))
        {
            return null;
        }

        try
        {
            var mine = (own() as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);
            if (mine is not null)
            {
                return mine;
            }
        }
        catch (ObjectDisposedException)
        {
        }

        return CanFallBack(serviceType) && !IsBlockedHostScoped(serviceType)
            ? (host as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey)
            : null;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    /// <exception cref="InvalidOperationException">没有注册对应键的服务时抛出</exception>
    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
        GetKeyedService(serviceType, serviceKey) ??
        throw new InvalidOperationException(
            $"No service for type '{serviceType}' with key '{serviceKey}' has been registered.");

    /// <summary>
    /// 允许随请求回退宿主的只读环境契约
    /// </summary>
    /// <remarks>
    /// 认证签发授权是宿主按请求作用域提供的只读状态，插件可读、不可伪造。
    /// 插件不能自行开启这套授权。
    /// </remarks>
    private static readonly Type[] s_ambientHostServices = [typeof(IHttpContextAccessor), typeof(IFurionAuthenticationGrantAccessor)];

    /// <summary>
    /// 会暴露宿主根容器的服务类型
    /// </summary>
    /// <remarks>
    /// 放行等于把宿主根容器交给插件。
    /// </remarks>
    private static readonly Type[] s_rootExposingServices = [typeof(IHost), typeof(IApplicationBuilder)];

    /// <summary>
    /// 宿主生命周期、服务器与启动期控制面类型
    /// </summary>
    /// <remarks>
    /// 唯一表在 <see cref="FurionHostSurfaceBoundary.ControlSurfaceServiceTypes"/>。
    /// </remarks>
    private static readonly FrozenSet<Type> s_blockedHostControlServices =
        FurionHostSurfaceBoundary.ControlSurfaceServiceTypes;

    /// <summary>
    /// 框架选项包装类型
    /// </summary>
    private static readonly Type[] s_frameworkOptionsWrappers =
        [typeof(IOptions<>), typeof(IOptionsSnapshot<>), typeof(IOptionsMonitor<>)];

    /// <summary>
    /// 判断服务类型是否为框架选项包装
    /// </summary>
    /// <remarks>
    /// 只对选项类型来自 Microsoft 或 System 程序集的包装返回真。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>是框架选项包装时为真</returns>
    private static bool IsFrameworkOptions(Type serviceType)
    {
        if (!serviceType.IsGenericType)
        {
            return false;
        }

        if (Array.IndexOf(s_frameworkOptionsWrappers, serviceType.GetGenericTypeDefinition()) < 0)
        {
            return false;
        }

        var optionsType = serviceType.GetGenericArguments()[0];
        var assemblyName = optionsType.Assembly.GetName().Name;
        return assemblyName is not null
               && (assemblyName.StartsWith("Microsoft.", StringComparison.Ordinal) ||
                   assemblyName.StartsWith("System.", StringComparison.Ordinal));
    }

    /// <summary>
    /// 判断当前视图能否回退宿主解析
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>允许回退时为真</returns>
    private bool CanFallBack(Type serviceType) =>
        AllowsHostFallback(serviceType, grantHostPlatformServices, grantPluginAdministration);

    /// <summary>
    /// 判断服务能否回退宿主解析
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <param name="grantHostPlatformServices">是否放开宿主服务回退</param>
    /// <param name="grantPluginAdministration">是否放开插件管理面</param>
    /// <returns>允许回退时为真</returns>
    internal static bool AllowsHostFallback(Type serviceType, bool grantHostPlatformServices, bool grantPluginAdministration) =>
        !IsHostControlSurface(serviceType)
        && (!IsPluginAdministrationSurface(serviceType) || grantPluginAdministration)
        && (grantHostPlatformServices || CanFallBackToHost(serviceType));

    /// <summary>
    /// 判断服务类型是否属于插件管理面
    /// </summary>
    /// <remarks>
    /// 这些服务在装卸期间仍由宿主持有，只有管理控制台可以访问。
    /// <c>Furion.Hosting</c> 与大脑程序集定义的机制面默认拒绝。
    /// 插件可见契约必须定义在 <c>Furion.Abstractions</c>。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>属于插件管理面返回真</returns>
    private static bool IsPluginAdministrationSurface(Type serviceType) =>
        s_blockedPluginAdministrationServices.Contains(serviceType)
        || FurionHostAssemblyNames.IsHostMechanismAssembly(serviceType.Assembly.GetName().Name);

    /// <summary>
    /// 插件管理面服务类型
    /// </summary>
    /// <remarks>
    /// 按类型判定，不按类型名字符串。
    /// </remarks>
    private static readonly FrozenSet<Type> s_blockedPluginAdministrationServices = FrozenSet.ToFrozenSet(
    [
        typeof(IFurionPluginAdministration),
        typeof(IFurionPluginLifecycleAdministration),
        typeof(IFurionPluginQuery),
        typeof(IFurionPluginLifecycleOperations),
        typeof(IFurionPluginRuntimeObservationAdministration),
        typeof(IFurionPluginTrustAdministration),
        typeof(IFurionPluginRegistry),
        typeof(IFurionPluginRegistryLifecycle),
        typeof(FurionPluginAdministration),
        typeof(FurionPluginRegistry),
        typeof(FurionPendingLedger),
        typeof(FurionPluginReclaimer),
        typeof(IFurionPackageTrustStore),
        typeof(IFurionPackageSignature),
        typeof(FurionPackageTrustStore),
        typeof(FurionPackageSignatureProtocol),
        typeof(IFurionHostLifecycle),
        typeof(FurionHostLifecycle),
        typeof(IFurionConfigurationAdministration),
        typeof(FurionConfigurationAdministration),
        typeof(IFurionPluginConfigurationAdministration),
        typeof(FurionPluginConfigurationAdministration),
        typeof(IFurionPluginStore),
        typeof(IFurionPluginStorage),
        typeof(FurionFileSystemPluginStore),
        typeof(FurionFileSystemPluginStorage),
        typeof(IFurionLogBuffer),
        typeof(FurionLogBuffer),
        typeof(IFurionEventBuffer),
        typeof(FurionEventBuffer)
    ]);

    /// <summary>
    /// 判断服务类型是否属于宿主控制面
    /// </summary>
    /// <remarks>
    /// 这些类型的实例能拿到宿主根容器、替换服务器或停止宿主。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>属于控制面返回真</returns>
    private static bool IsHostControlSurface(Type serviceType) =>
        s_rootExposingServices.Contains(serviceType) || IsBlockedHostControlService(serviceType);

    /// <summary>
    /// 判断服务类型是否为复数服务
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>是复数服务时为真</returns>
    private static bool IsEnumerable(Type serviceType) =>
        serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>);

    /// <summary>
    /// 判断服务类型是否被宿主作用域回退拦截
    /// </summary>
    /// <remarks>
    /// 根激活期、单例与请求外的插件自建作用域拦截，请求内持有宿主作用域句柄时放行。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>被拦截返回真</returns>
    private bool IsBlockedHostScoped(Type serviceType) =>
        blockHostScopedFallback && (isHostScoped?.Invoke(serviceType) ?? false);

    /// <summary>
    /// 判断是否随请求生效的环境契约
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>环境契约返回真</returns>
    internal static bool IsAmbientHostService(Type serviceType) => s_ambientHostServices.Contains(serviceType);

    /// <summary>
    /// 按宿主纪律判断能否回退
    /// </summary>
    /// <remarks>
    /// 只放行框架自带类型与随请求生效的环境契约。
    /// 宿主控制面、大脑选项的包装与泛型实参来自可回收程序集的类型不回退。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <returns>允许回退时为真</returns>
    private static bool CanFallBackToHost(Type serviceType)
        => !IsHostControlSurface(serviceType)
           && !HasCollectibleGenericArgument(serviceType)
           && (s_ambientHostServices.Contains(serviceType)
               || (IsFrameworkContract(serviceType) && !IsFurionOptionsWrapper(serviceType)));

    /// <summary>
    /// 泛型实参豁免的框架契约类型
    /// </summary>
    private static readonly Type[] s_collectibleArgumentExemptGenerics =
    [
        typeof(IHtmlHelper<>)
    ];

    /// <summary>
    /// 判断泛型实参是否来自可回收装载上下文
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>任一泛型实参来自可回收程序集时为真</returns>
    private static bool HasCollectibleGenericArgument(Type serviceType)
    {
        if (!serviceType.IsGenericType)
        {
            return false;
        }

        foreach (var exemptGeneric in s_collectibleArgumentExemptGenerics)
        {
            if (serviceType.GetGenericTypeDefinition() == exemptGeneric)
            {
                return false;
            }
        }

        foreach (var argument in serviceType.GetGenericArguments())
        {
            if (argument.Assembly.IsCollectible)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断服务类型是否为宿主控制面类型
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>属于控制面时返回真</returns>
    private static bool IsBlockedHostControlService(Type serviceType) =>
        s_blockedHostControlServices.Contains(serviceType)
        || (serviceType.FullName is { } fullName && s_blockedLegacyHostControlServiceNames.Contains(fullName));

    /// <summary>
    /// 已过时的宿主生命周期接口完整类型名
    /// </summary>
    private static readonly FrozenSet<string> s_blockedLegacyHostControlServiceNames = FrozenSet.ToFrozenSet(
    [
        "Microsoft.AspNetCore.Hosting.IApplicationLifetime",
        "Microsoft.AspNetCore.Hosting.IHostingEnvironment"
    ], StringComparer.Ordinal);

    /// <summary>
    /// 判断服务类型是否来自框架程序集
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>来自框架程序集时为真</returns>
    private static bool IsFrameworkContract(Type serviceType)
    {
        var assemblyName = serviceType.Assembly.GetName().Name;
        return assemblyName is not null
               && (assemblyName.StartsWith("Microsoft.", StringComparison.Ordinal)
                   || assemblyName.StartsWith("System.", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "netstandard", StringComparison.Ordinal)
                   || string.Equals(assemblyName, "mscorlib", StringComparison.Ordinal));
    }

    /// <summary>
    /// 选项配置查询类型的缓存
    /// </summary>
    /// <remarks>
    /// 键是弱引用，插件卸载后条目随之消失。
    /// </remarks>
    private static readonly ConditionalWeakTable<Type, Type[]> s_optionsConfigurationQueries = new();

    /// <summary>
    /// 判断插件自有容器是否为本选项登记过配置
    /// </summary>
    /// <param name="provider">插件自有容器</param>
    /// <param name="optionsType">选项类型</param>
    /// <returns>插件登记过配置时为真</returns>
    private static bool HasOwnOptionsConfiguration(IServiceProvider provider, Type optionsType)
    {
        var queries = s_optionsConfigurationQueries.GetValue(optionsType, static type =>
        [
            typeof(IEnumerable<>).MakeGenericType(typeof(IConfigureOptions<>).MakeGenericType(type)),
            typeof(IEnumerable<>).MakeGenericType(typeof(IPostConfigureOptions<>).MakeGenericType(type))
        ]);

        foreach (var query in queries)
        {
            if (TryGetService(provider, query) is not IEnumerable configurations)
            {
                continue;
            }

            foreach (var _ in configurations)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断服务类型是否为大脑选项包装
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>是大脑选项包装时为真</returns>
    private static bool IsFurionOptionsWrapper(Type serviceType)
    {
        if (!serviceType.IsGenericType)
        {
            return false;
        }

        return Array.IndexOf(s_frameworkOptionsWrappers, serviceType.GetGenericTypeDefinition()) >= 0 &&
               IsFurionAssembly(serviceType.GetGenericArguments()[0]);
    }

    /// <summary>
    /// 判断类型是否来自大脑或契约程序集
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>类型来自大脑或契约程序集时为真</returns>
    private static bool IsFurionAssembly(Type serviceType)
    {
        var assembly = serviceType.Assembly;
        return assembly == typeof(FurionPluginServiceScope).Assembly
               || assembly == typeof(IFurionPlugin).Assembly;
    }

    /// <summary>
    /// 只产出受限视图作用域的作用域工厂
    /// </summary>
    /// <remarks>
    /// 新作用域仍是受限视图，插件拿不到底层容器。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="own">插件自有服务提供者</param>
    /// <param name="host">宿主回退面</param>
    /// <param name="identityProvider">身份提供者，可为空</param>
    /// <param name="crossPluginResolver">跨插件解析器，可为空</param>
    /// <param name="grantHostPlatformServices">是否放开宿主服务回退</param>
    /// <param name="grantPluginAdministration">是否放开插件管理面</param>
    /// <param name="blockHostScopedFallback">是否拦截宿主作用域服务回退</param>
    /// <param name="isHostScoped">判断服务类型在宿主中是否按作用域注册</param>
    /// <param name="crossPluginCanResolve">判断跨插件是否有提供方，可为空</param>
    /// <param name="crossPluginResolveAll">枚举跨插件动态注册全部提供方，可为空</param>
    /// <param name="isProtectedAdministrationContract">判断管理面契约对当前消费者是否受保护，可为空</param>
    /// <param name="isPluginOwned">判断服务类型是否由本插件登记，默认空</param>
    private sealed class FurionPluginScopeFactory(
        string pluginId,
        Func<IServiceProvider> own,
        IServiceProvider host,
        IFurionPluginIdentityProvider? identityProvider,
        Func<Type, string, FurionCrossPluginResult?>? crossPluginResolver,
        bool grantHostPlatformServices,
        bool grantPluginAdministration,
        bool blockHostScopedFallback,
        Func<Type, bool>? isHostScoped,
        Func<Type, bool>? crossPluginCanResolve,
        Func<Type, string, IEnumerable<object>>? crossPluginResolveAll,
        Func<Type, bool>? isProtectedAdministrationContract,
        Func<Type, bool>? isPluginOwned = null) : IServiceScopeFactory
    {
        /// <inheritdoc />
        public IServiceScope CreateScope()
        {
            var inner = own().CreateScope();
            return new FurionPluginScope(
                new FurionPluginServiceScope(pluginId, () => inner.ServiceProvider, host, identityProvider,
                    crossPluginResolver, grantHostPlatformServices, grantPluginAdministration, blockHostScopedFallback,
                    isHostScoped, crossPluginCanResolve, crossPluginResolveAll, isProtectedAdministrationContract, isPluginOwned: isPluginOwned),
                inner);
        }
    }

    /// <summary>
    /// 受限视图作用域
    /// </summary>
    /// <remarks>
    /// 作用域释放时释放底层插件容器作用域，优先异步释放。
    /// </remarks>
    /// <param name="provider">受限视图</param>
    /// <param name="inner">插件自有容器作用域</param>
    private sealed class FurionPluginScope(IServiceProvider provider, IServiceScope inner)
        : IServiceScope, IAsyncDisposable
    {
        /// <inheritdoc />
        public IServiceProvider ServiceProvider => provider;

        /// <summary>
        /// 优先异步释放底层作用域
        /// </summary>
        public ValueTask DisposeAsync()
        {
            if (inner is IAsyncDisposable asyncDisposable)
            {
                return asyncDisposable.DisposeAsync();
            }

            inner.Dispose();
            return ValueTask.CompletedTask;
        }

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();
    }
}
