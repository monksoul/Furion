// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Events;

/// <summary>
/// 进程内事件总线
/// </summary>
/// <remarks>
/// 同一进程内按事件类型收发消息，归属按插件与租户自动绑定，调用方不能自报。
/// 处理器抛异常或超时只记失败，不中断其余处理器，也不抛给发布方。
/// 实现必须线程安全，发布成功不代表处理器都成功，确认处理结果查投递统计。
/// </remarks>
public interface IFurionEventBus
{
    /// <summary>
    /// 订阅事件
    /// </summary>
    /// <remarks>
    /// 默认归属当前插件，插件卸载或被禁用时自动清理。
    /// 指定归属时按归属插件清理，句柄释放后即取消订阅。
    /// </remarks>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="handler">收到事件后要执行的委托</param>
    /// <param name="ownerPluginId">归属插件标识，默认空表示当前插件</param>
    /// <returns>取消订阅句柄，释放即取消订阅</returns>
    /// <exception cref="ArgumentNullException">事件处理器为空时抛出</exception>
    /// <exception cref="ArgumentException">显式传入的归属插件标识为空或只含空白时抛出</exception>
    IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null);

    /// <summary>
    /// 广播事件
    /// </summary>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="payload">事件负载，即要发送的数据</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">事件负载为空时抛出</exception>
    /// <exception cref="FurionEventException">发布宿主专属事件或同链发布深度超限时抛出</exception>
    /// <exception cref="OperationCanceledException">发布令牌取消时抛出</exception>
    Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把事件定向发布给指定插件
    /// </summary>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="pluginId">目标插件标识</param>
    /// <param name="payload">事件负载，即要发送的数据</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentException">目标插件标识为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentNullException">事件负载为空时抛出</exception>
    /// <exception cref="FurionEventException">发布宿主专属事件或同链发布深度超限时抛出</exception>
    /// <exception cref="OperationCanceledException">发布令牌取消时抛出</exception>
    Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把事件定向发布给指定目标
    /// </summary>
    /// <remarks>
    /// 目标里可以带上租户维度。
    /// 实现方不支持时直接抛异常，不会静默降级为广播。
    /// </remarks>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="target">定向目标，目标租户为空时按发布方当前租户解析</param>
    /// <param name="payload">事件负载，即要发送的数据</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">定向目标或事件负载为空时抛出</exception>
    /// <exception cref="OperationCanceledException">发布令牌取消时抛出</exception>
    /// <exception cref="NotSupportedException">实现方不支持定向到租户时抛出</exception>
    Task PublishToTargetAsync<T>(FurionEventTarget target, T payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// 按键分区有序发布事件
    /// </summary>
    /// <remarks>
    /// 同一个分区键上的事件按发布顺序投递。
    /// 实现方不支持时直接抛异常，不会静默降级为无序发布。
    /// </remarks>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="payload">事件负载，即要发送的数据</param>
    /// <param name="partitionKey">分区键，同一个键上的事件按顺序投递</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">事件负载为空时抛出</exception>
    /// <exception cref="ArgumentException">分区键为空或只含空白时抛出</exception>
    /// <exception cref="FurionEventException">分区重入、分区满、发布深度超限或发布宿主专属事件时抛出</exception>
    /// <exception cref="OperationCanceledException">发布令牌取消或订阅方取消时抛出</exception>
    /// <exception cref="NotSupportedException">实现方不支持按分区有序投递时抛出</exception>
    Task PublishOrderedAsync<T>(T payload, string partitionKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// 查询订阅清单
    /// </summary>
    /// <remarks>
    /// 没有观测面时直接抛出，不会返回空清单。
    /// </remarks>
    /// <param name="query">查询过滤条件，默认空表示作用域内全部订阅</param>
    /// <returns>订阅条目清单</returns>
    /// <exception cref="NotSupportedException">实现方没有观测面时抛出</exception>
    IReadOnlyList<FurionEventSubscriptionSnapshot> GetSubscriptions(FurionEventSubscriptionQuery? query = null);

    /// <summary>
    /// 查询投递统计
    /// </summary>
    /// <remarks>
    /// 没有装配观测面时直接抛出，不返回全 0 统计。
    /// </remarks>
    /// <param name="pluginId">插件标识，默认空表示统计全部</param>
    /// <returns>投递统计</returns>
    /// <exception cref="NotSupportedException">实现方没有装配观测面时抛出</exception>
    FurionEventDeliveryStatistics GetDeliveryStatistics(string? pluginId = null);
}
