// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 零订阅发布观测缓冲的测试
/// </summary>
/// <remarks>
/// 普通事件无匹配订阅时不追加事件缓冲。
/// 可观测事件无订阅者也追加缓冲。
/// </remarks>
public sealed class FurionEventBusZeroSubscriberTests
{
    /// <summary>
    /// 验证零订阅发布不分配匹配清单
    /// </summary>
    /// <remarks>
    /// 零订阅是高频常态，发布路径必须直接返回，不能每次建一个匹配清单。
    /// 阈值按每次发布不超过 290 字节计算，留出异步状态机的基础开销余量。
    /// </remarks>
    [Test]
    public async Task Publish_WithoutSubscribers_DoesNotAllocateMatchList()
    {
        const int iterations = 20000;
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, new FurionEventBuffer());
        for (var warmup = 0; warmup < 100; warmup++)
        {
            await bus.PublishAsync("warmup");
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < iterations; index++)
        {
            await bus.PublishAsync("nobody-listens");
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(allocated).IsLessThan(iterations * 290L);
    }

    /// <summary>
    /// 验证无订阅发布不追加事件缓冲
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_WithoutSubscribers_DoesNotTouchBuffer(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, buffer);

        await bus.PublishAsync("nobody-listens", cancellationToken);

        await Assert.That(buffer.Count).IsEqualTo(0);
    }

    /// <summary>
    /// 验证可观测事件无订阅者也追加事件缓冲
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_ObservableEvent_RecordsBufferWithoutSubscribers(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, buffer);

        await bus.PublishAsync(new FurionPluginReloadedEvent("demo", "1.0.0"), cancellationToken);

        var page = buffer.Query(null, null, null, page: 1, pageSize: 10);
        var record = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(record.EventType).IsEqualTo(typeof(FurionPluginReloadedEvent).FullName);
    }

    /// <summary>
    /// 验证故障类事件按声明的级别写入关键事件缓冲
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_FailureEvent_RecordsDeclaredLevel(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, buffer);

        await bus.PublishAsync(new FurionPluginFailedEvent("demo", "boom"), cancellationToken);

        var page = buffer.Query(null, null, LogLevel.Warning, page: 1, pageSize: 10);
        var record = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(record.Level).IsEqualTo(LogLevel.Warning);
        await Assert.That(record.ErrorCode).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
        await Assert.That(record.Outcome).IsEqualTo("failed");
        await Assert.That(record.TargetPluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证普通事件仍按 Info 记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_NormalEvent_RecordsInfoLevel(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, buffer);

        await bus.PublishAsync(new FurionPluginReloadedEvent("demo", "1.0.0"), cancellationToken);

        var page = buffer.Query(null, null, null, page: 1, pageSize: 10);
        var record = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(record.Level).IsEqualTo(LogLevel.Information);
    }

    /// <summary>
    /// 验证无订阅发布只累加发布计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_WithoutSubscribers_StillCountsPublished(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);

        await bus.PublishAsync("nobody-listens", cancellationToken);

        var stats = bus.GetDeliveryStatistics(FurionDefaults.BrainId);
        await Assert.That(stats.Published).IsEqualTo(1);
        await Assert.That(stats.Delivered).IsEqualTo(0);
    }

    /// <summary>
    /// 验证命中订阅的发布追加事件缓冲
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_WithSubscribers_RecordsBuffer(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, buffer);
        bus.Subscribe<string>((_, _) => Task.CompletedTask, FurionDefaults.BrainId);

        await bus.PublishAsync("hello", cancellationToken);

        await Assert.That(buffer.Count > 0).IsTrue();
    }
}
