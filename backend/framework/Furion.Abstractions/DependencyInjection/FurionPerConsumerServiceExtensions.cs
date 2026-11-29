// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.DependencyInjection;

/// <summary>
/// 按消费方隔离服务的注册扩展
/// </summary>
/// <remarks>
/// 在提供方插件里注册一次，其他插件来取时各拿一份，互不干扰。
/// </remarks>
public static class FurionPerConsumerServiceExtensions
{
    /// <summary>
    /// 注册一个按消费方隔离的服务
    /// </summary>
    /// <remarks>
    /// 每个插件来取时都拿到自己的一份，提供方或消费方卸载时一起释放。
    /// 适合调度器这类要按消费方分开数据的服务。
    /// </remarks>
    /// <typeparam name="TService">服务类型，必须是引用类型</typeparam>
    /// <param name="services">服务集合，注册写入此集合</param>
    /// <param name="factory">按消费方创建服务的工厂</param>
    /// <returns>传进来的服务集合</returns>
    /// <exception cref="ArgumentNullException">服务集合或工厂为空时抛出</exception>
    public static IServiceCollection AddPerConsumer<TService>(
        this IServiceCollection services,
        Func<FurionConsumerContext, TService> factory)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(factory);
        services.AddSingleton(new FurionPerConsumerRegistration(
            typeof(TService),
            factory));
        return services;
    }
}
