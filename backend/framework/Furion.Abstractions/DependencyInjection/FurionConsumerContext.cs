// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.DependencyInjection;

/// <summary>
/// 取按消费方隔离的服务时交给工厂的信息
/// </summary>
/// <remarks>
/// 按消费方隔离指每个来取服务的插件各拿一份，互不共用。
/// </remarks>
public sealed class FurionConsumerContext
{
    /// <summary>
    /// 创建消费方上下文
    /// </summary>
    /// <param name="consumerPluginId">来取服务的插件标识</param>
    /// <param name="ownerServices">提供服务的插件自己的服务提供器</param>
    /// <param name="consumerView">来取服务的插件的服务视图</param>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentNullException">插件标识、服务提供器或消费方视图为 null 时抛出</exception>
    public FurionConsumerContext(string consumerPluginId, IServiceProvider ownerServices, IServiceProvider consumerView)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerPluginId);
        ArgumentNullException.ThrowIfNull(ownerServices);
        ArgumentNullException.ThrowIfNull(consumerView);
        ConsumerPluginId = consumerPluginId;
        OwnerServices = ownerServices;
        ConsumerView = consumerView;
    }

    /// <summary>
    /// 来取服务的插件标识
    /// </summary>
    public string ConsumerPluginId { get; }

    /// <summary>
    /// 来取服务的插件的服务视图
    /// </summary>
    /// <remarks>
    /// 与消费方同寿，能解析消费方自有服务、跨插件契约、插件身份与环境型宿主服务。
    /// 需要消费方作用域时对它取 <see cref="IServiceScopeFactory" /> 建作用域，用完释放。
    /// 工厂绝不能让缓存的单例捕获一个请求结束即释放的作用域。
    /// </remarks>
    public IServiceProvider ConsumerView { get; }

    /// <summary>
    /// 提供服务的插件自己的服务提供器
    /// </summary>
    /// <remarks>
    /// 工厂要取提供方自己注册的单例时用它。
    /// </remarks>
    public IServiceProvider OwnerServices { get; }
}
