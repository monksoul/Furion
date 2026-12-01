// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 事件总线投递期订阅变更测试
/// </summary>
/// <remarks>
/// 处理器在投递过程中新增或释放订阅时，本次投递按开始时的订阅集合完成，后续投递按新集合执行。
/// 投递不得因订阅集合变更而抛异常或挂死。
/// </remarks>
public sealed class FurionEventBusMutationTests
{
    /// <summary>
    /// 验证处理器投递中新增订阅只对后续投递生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_HandlerSubscribesDuringDispatch_AppliesToNextPublishOnly(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var firstDeliveries = 0;
        var addedDeliveries = 0;
        IDisposable? added = null;
        using var original = bus.Subscribe<MutationEvent>((_, _) =>
        {
            Interlocked.Increment(ref firstDeliveries);
            added ??= bus.Subscribe<MutationEvent>((_, _) =>
            {
                Interlocked.Increment(ref addedDeliveries);
                return Task.CompletedTask;
            });
            return Task.CompletedTask;
        });

        await bus.PublishAsync(new MutationEvent(), cancellationToken);
        await Assert.That(Volatile.Read(ref firstDeliveries)).IsEqualTo(1);
        await Assert.That(Volatile.Read(ref addedDeliveries)).IsEqualTo(0);

        await bus.PublishAsync(new MutationEvent(), cancellationToken);
        await Assert.That(Volatile.Read(ref firstDeliveries)).IsEqualTo(2);
        await Assert.That(Volatile.Read(ref addedDeliveries)).IsEqualTo(1);
        added?.Dispose();
    }

    /// <summary>
    /// 验证处理器投递中释放自身订阅后不再收到后续投递
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_HandlerDisposesOwnSubscription_StopsReceivingLaterPublishes(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var deliveries = 0;
        IDisposable? subscription = null;
        subscription = bus.Subscribe<MutationEvent>((_, _) =>
        {
            Interlocked.Increment(ref deliveries);
            subscription?.Dispose();
            return Task.CompletedTask;
        });

        await bus.PublishAsync(new MutationEvent(), cancellationToken);
        await bus.PublishAsync(new MutationEvent(), cancellationToken);

        await Assert.That(Volatile.Read(ref deliveries)).IsEqualTo(1);
    }

    /// <summary>
    /// 投递期变更测试事件
    /// </summary>
    private sealed record MutationEvent;
}
