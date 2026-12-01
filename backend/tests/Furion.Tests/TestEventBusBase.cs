// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Tests;

/// <summary>
/// 事件总线测试替身基类
/// </summary>
/// <remarks>
/// 只要求实现订阅、广播与定向广播三个核心成员。
/// 其余可选面默认按不支持抛出，测试需要用哪个就覆写哪个。
/// 订阅的归属参数为空时转到无归属订阅，非空时抛出 <see cref="NotSupportedException" />。
/// </remarks>
internal abstract class TestEventBusBase : IFurionEventBus
{
    /// <inheritdoc />
    public virtual IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null)
        => ownerPluginId is null
            ? SubscribeCore(handler)
            : throw new NotSupportedException("The test event bus does not support explicit subscription ownership.");

    /// <summary>
    /// 无归属订阅
    /// </summary>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="handler">处理器</param>
    /// <returns>取消订阅句柄</returns>
    protected abstract IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler);

    /// <inheritdoc />
    public abstract Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public virtual Task PublishToTargetAsync<T>(FurionEventTarget target, T payload, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The test event bus does not support targeted publishing.");

    /// <inheritdoc />
    public virtual Task PublishOrderedAsync<T>(T payload, string partitionKey, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The test event bus does not support ordered publishing.");

    /// <inheritdoc />
    public virtual IReadOnlyList<FurionEventSubscriptionSnapshot> GetSubscriptions(FurionEventSubscriptionQuery? query = null)
        => throw new NotSupportedException("The test event bus does not expose subscriptions.");

    /// <inheritdoc />
    public virtual FurionEventDeliveryStatistics GetDeliveryStatistics(string? pluginId = null)
        => throw new NotSupportedException("The test event bus does not expose delivery statistics.");
}
