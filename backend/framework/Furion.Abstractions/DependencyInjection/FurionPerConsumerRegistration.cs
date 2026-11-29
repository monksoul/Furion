// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.DependencyInjection;

/// <summary>
/// 按消费方隔离的服务注册说明
/// </summary>
/// <remarks>
/// 消费方是来取服务的插件，每个消费方各拿一份实例。
/// 普通服务注册不要用这个类型，只有确实要按消费方隔离时才用。
/// </remarks>
internal sealed class FurionPerConsumerRegistration
{
    /// <summary>
    /// 创建按消费方隔离的注册说明
    /// </summary>
    /// <remarks>
    /// 提供方或消费方卸载时这些实例一起释放，不能选别的生存期。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="perConsumerFactory">按消费方创建服务的工厂</param>
    /// <exception cref="ArgumentNullException">服务类型或工厂为空时抛出</exception>
    internal FurionPerConsumerRegistration(Type serviceType, Func<FurionConsumerContext, object> perConsumerFactory)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        ArgumentNullException.ThrowIfNull(perConsumerFactory);
        ServiceType = serviceType;
        PerConsumerFactory = perConsumerFactory;
    }

    /// <summary>
    /// 服务类型
    /// </summary>
    internal Type ServiceType { get; }

    /// <summary>
    /// 按消费方创建服务的工厂
    /// </summary>
    internal Func<FurionConsumerContext, object> PerConsumerFactory { get; }
}
