// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 记录宿主每个服务类型生存期的索引
/// </summary>
/// <remarks>
/// 索引按最近一次观察的宿主服务集合构建。
/// 服务集合必须是启动期持续累积的同一实例。
/// </remarks>
internal sealed class FurionHostServiceLifetimes
{
    /// <summary>
    /// 当前观察的服务集合
    /// </summary>
    private volatile IServiceCollection _services;

    /// <summary>
    /// 服务类型到生存期的索引
    /// </summary>
    private Dictionary<Type, ServiceLifetime>? _lifetimes;

    /// <summary>
    /// 初始化宿主服务生存期索引
    /// </summary>
    /// <param name="services">宿主服务集合，须为启动期持续累积的同一实例</param>
    /// <exception cref="ArgumentNullException">服务集合为空时抛出</exception>
    public FurionHostServiceLifetimes(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
    }

    /// <summary>
    /// 换用最新的宿主服务集合
    /// </summary>
    /// <param name="services">最新的宿主服务集合</param>
    /// <exception cref="ArgumentNullException">服务集合为空时抛出</exception>
    internal void Observe(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _lifetimes = null;
        ObservationCount++;
    }

    /// <summary>
    /// 取当前宿主服务登记的快照
    /// </summary>
    /// <returns>服务登记快照</returns>
    internal IReadOnlyList<ServiceDescriptor> SnapshotDescriptors() => [.. _services];

    /// <summary>
    /// 已观察次数
    /// </summary>
    internal int ObservationCount { get; private set; }

    /// <summary>
    /// 判断服务类型在宿主中是否按作用域注册
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>按作用域注册返回真，其余返回假</returns>
    public bool IsScoped(Type serviceType)
    {
        var lifetimes = Volatile.Read(ref _lifetimes) ?? Build();
        if (lifetimes.TryGetValue(serviceType, out var lifetime))
        {
            return lifetime == ServiceLifetime.Scoped;
        }

        return serviceType.IsConstructedGenericType
            && lifetimes.TryGetValue(serviceType.GetGenericTypeDefinition(), out var openGenericLifetime)
            && openGenericLifetime == ServiceLifetime.Scoped;
    }

    /// <summary>
    /// 按当前服务集合构建生存期索引
    /// </summary>
    /// <remarks>
    /// 同一服务类型的多次注册以最后一次为准。
    /// </remarks>
    /// <returns>服务类型到生存期的索引</returns>
    private Dictionary<Type, ServiceLifetime> Build()
    {
        var lifetimes = new Dictionary<Type, ServiceLifetime>();
        foreach (var descriptor in _services)
        {
            lifetimes[descriptor.ServiceType] = descriptor.Lifetime;
        }

        Volatile.Write(ref _lifetimes, lifetimes);
        return lifetimes;
    }
}
