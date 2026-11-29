// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 事件分区顺序行为的测试
/// </summary>
/// <remarks>
/// 覆盖同分区串行、跨分区并行与分区内失败隔离。
/// 分区里在途投递达到上限时直接拒绝，不排队等待。
/// 分区停用后从表里移除，再次发布时重建新分区，停用可重复调用。
/// </remarks>
public sealed class FurionEventOrderingTests
{
    /// <summary>
    /// 验证同分区内按调用顺序串行投递
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_SamePartition_DeliversInOrder(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext();
        var received = new ConcurrentQueue<int>();
        testContext.Bus.Subscribe<int>((payload, _) =>
        {
            received.Enqueue(payload);
            return Task.CompletedTask;
        }, "demo");

        for (var index = 0; index < 5; index++)
        {
            await testContext.Bus.PublishOrderedAsync(index, "aggregate-1", cancellationToken);
        }

        await Assert.That(received).IsEquivalentTo([0, 1, 2, 3, 4], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证跨分区并行互不等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_DifferentPartitions_RunInParallel(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext();
        var started = new TaskCompletionSource();
        var gate = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        testContext.Bus.Subscribe<string>(async (payload, _) =>
        {
            if (payload == "first")
            {
                started.TrySetResult();
                await gate.Task;
                return;
            }

            second.TrySetResult();
        }, "demo");

        var blocked = testContext.Bus.PublishOrderedAsync("first", "aggregate-a", cancellationToken);
        await started.Task.WaitAsync(cancellationToken);

        await testContext.Bus.PublishOrderedAsync("second", "aggregate-b", cancellationToken);

        await Assert.That(second.Task).IsCompleted();
        gate.SetResult();
        await blocked;
    }

    /// <summary>
    /// 验证分区内失败只影响自身且绝不阻塞后续与其他分区
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_Failure_DoesNotBlockOthers(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext();
        var received = new ConcurrentQueue<string>();
        testContext.Bus.Subscribe<string>((payload, _) =>
        {
            if (payload == "bad")
            {
                throw new InvalidOperationException("bad");
            }

            received.Enqueue(payload);
            return Task.CompletedTask;
        }, "demo");

        await testContext.Bus.PublishOrderedAsync("bad", "aggregate-1", cancellationToken);
        await testContext.Bus.PublishOrderedAsync("good", "aggregate-1", cancellationToken);
        await testContext.Bus.PublishOrderedAsync("other", "aggregate-2", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["good", "other"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证分区执行中数量上限明确拒绝而非排队
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_PartitionFull_Throws(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext(options: new FurionEventOptions { MaxPartitionQueueDepth = 1 });
        var started = new TaskCompletionSource();
        var gate = new TaskCompletionSource();
        testContext.Bus.Subscribe<string>(async (_, _) =>
        {
            started.TrySetResult();
            await gate.Task;
        }, "demo");

        var blocked = testContext.Bus.PublishOrderedAsync("first", "aggregate-1", cancellationToken);
        await started.Task.WaitAsync(cancellationToken);

        var exception = (await Assert.That(() => testContext.Bus.PublishOrderedAsync("second", "aggregate-1", cancellationToken)).ThrowsExactly<FurionEventException>())!;

        await Assert.That(exception.Code).IsEqualTo("event.partition_full");
        gate.SetResult();
        await blocked;
    }

    /// <summary>
    /// 验证空分区键与空载荷校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext();
        var exception = (await Assert.That(() => testContext.Bus.PublishOrderedAsync("payload", " ", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("partitionKey");
        var exception2 = (await Assert.That(() => testContext.Bus.PublishOrderedAsync<string>(null!, "aggregate-1", cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("payload");
    }

    /// <summary>
    /// 验证已停用的分区被移除并在下次发布时重建
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishOrdered_RetiredPartition_Rebuilds(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext();
        var field = typeof(FurionEventBus).GetField("_partitions", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var partitions = (ConcurrentDictionary<string, FurionEventPartition>)field.GetValue(testContext.Bus)!;
        var stale = new FurionEventPartition("aggregate-1", FurionDefaults.BrainId, 4);
        await Assert.That(stale.TryRetire()).IsTrue();
        partitions[FurionDefaults.BrainId + '\u001f' + "aggregate-1"] = stale;

        var received = new ConcurrentQueue<string>();
        testContext.Bus.Subscribe<string>((payload, _) =>
        {
            received.Enqueue(payload);
            return Task.CompletedTask;
        });

        await testContext.Bus.PublishOrderedAsync("payload", "aggregate-1", cancellationToken);

        await Assert.That(received).IsEquivalentTo(["payload"], CollectionOrdering.Matching);
        await Assert.That(partitions).IsEmpty();
    }

    /// <summary>
    /// 验证分区在途计数与停用操作的结果稳定可预期
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Partition_PendingAndRetire_AreDeterministic(CancellationToken cancellationToken)
    {
        var partition = new FurionEventPartition("aggregate-1", "demo", 4);
        var started = new TaskCompletionSource();
        var gate = new TaskCompletionSource();
        await Assert.That(partition.TryEnqueue(async _ =>
        {
            started.TrySetResult();
            await gate.Task;
        }, out var delivery, cancellationToken)).IsTrue();
        await started.Task.WaitAsync(cancellationToken);

        await Assert.That(partition.Pending).IsEqualTo(1);
        await Assert.That(partition.TryRetire()).IsFalse();
        gate.SetResult();
        await delivery;
        await Assert.That(partition.Pending).IsEqualTo(0);
        await Assert.That(partition.TryRetire()).IsTrue();
        await Assert.That(partition.TryRetire()).IsFalse();
        await Assert.That(partition.TryEnqueue(_ => Task.CompletedTask, out _, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证卸载取消执行中分区投递并释放分区链
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RemoveAll_CancelsInFlightDeliveryAndReleasesPartitions(CancellationToken cancellationToken)
    {
        using var testContext = new EventTestContext();
        var started = new TaskCompletionSource();
        var canceled = new TaskCompletionSource();
        testContext.Bus.Subscribe<string>(async (_, cancellationToken) =>
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                canceled.TrySetResult();
                throw;
            }
        }, "demo");

        var delivery = testContext.Bus.PublishOrderedAsync("payload", "aggregate-1", cancellationToken);
        await started.Task.WaitAsync(cancellationToken);

        await testContext.Bus.RemoveAllAsync("demo");

        await Assert.That(() => delivery).Throws<OperationCanceledException>();
        await canceled.Task.WaitAsync(cancellationToken);
        await Assert.That(testContext.Bus.GetDeliveryStatistics("demo").Partitions).IsEqualTo(0);
        await Assert.That(testContext.Bus.GetDeliveryStatistics("demo").Handlers).IsEqualTo(0);
    }
}
