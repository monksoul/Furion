// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 执行中守卫按请求唯一令牌占槽的测试
/// </summary>
/// <remarks>
/// 同插件同范围的并发请求各占一槽，完成时按各自令牌精确注销。
/// 等待一律限时，不睡眠不轮询。
/// </remarks>
public sealed class FurionGuardPerRequestTests
{
    /// <summary>
    /// 验证同插件并发请求各占一槽且全部完成后无残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Guards_ConcurrentRequests_EachOccupySlot(CancellationToken cancellationToken)
    {
        const int concurrency = 8;
        const int timeoutSeconds = 10;
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { ActiveGuardLimit = 64 });
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = 0;
        var tasks = Enumerable.Range(0, concurrency).Select(_ => Task.Run(async () =>
        {
            var token = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(1)));
            await Assert.That(token).IsNotNull();
            if (Interlocked.Increment(ref pending) == concurrency)
            {
                arrived.TrySetResult();
            }

            await release.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds), cancellationToken);
            store.CompleteGuard(token);
        }, cancellationToken)).ToArray();

        var allArrived = await Task.WhenAny(arrived.Task, Task.Delay(TimeSpan.FromSeconds(timeoutSeconds), cancellationToken));
        await Assert.That(allArrived).IsSameReferenceAs(arrived.Task);
        await Assert.That(store.GetGuards("demo")).Count().IsEqualTo(concurrency);

        release.TrySetResult();
        var all = Task.WhenAll(tasks);
        var allCompleted = await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(timeoutSeconds), cancellationToken));
        await Assert.That(allCompleted).IsSameReferenceAs(all);
        await all;
        await Assert.That(store.GetGuards("demo")).IsEmpty();
    }

    /// <summary>
    /// 验证非并发的单请求登记与注销
    /// </summary>
    [Test]
    public async Task Guards_SingleRequest_RegistersAndCompletes()
    {
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { ActiveGuardLimit = 4 });
        var now = DateTimeOffset.UtcNow;

        var first = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, now.AddSeconds(5)));
        var second = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, now.AddSeconds(5)));

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        await Assert.That(second)!.IsNotEqualTo(first);
        await Assert.That(store.GetGuards("demo")).Count().IsEqualTo(2);

        store.CompleteGuard(first);
        await Assert.That(store.GetGuards("demo")).HasSingleItem();
        store.CompleteGuard(second);
        await Assert.That(store.GetGuards("demo")).IsEmpty();
    }

    /// <summary>
    /// 验证执行中守卫总数上限保护
    /// </summary>
    [Test]
    public async Task Guards_ActiveGuardLimit_RejectsBeyondLimit()
    {
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { ActiveGuardLimit = 2 });
        var now = DateTimeOffset.UtcNow;

        var first = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, now.AddSeconds(5)));
        var second = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, now.AddSeconds(5)));
        var rejected = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, now.AddSeconds(5)));

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        await Assert.That(rejected).IsNull();
        await Assert.That(store.GetGuards(null)).Count().IsEqualTo(2);

        store.CompleteGuard(first);
        var third = store.RegisterGuard(new FurionWatchdogGuardRecord("other", "invocation", "gate", now, now.AddSeconds(5)));
        await Assert.That(third).IsNotNull();
        await Assert.That(store.GetGuards(null)).Count().IsEqualTo(2);
    }

    /// <summary>
    /// 验证完成只注销令牌对应的那一槽，不影响同插件同范围的其他守卫
    /// </summary>
    [Test]
    public async Task CompleteGuard_Token_RemovesOnlyMatchingSlot()
    {
        var store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions { ActiveGuardLimit = 8 });
        var now = DateTimeOffset.UtcNow;
        var firstDeadline = now.AddSeconds(10);
        var secondDeadline = now.AddSeconds(20);

        var first = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, firstDeadline));
        var second = store.RegisterGuard(new FurionWatchdogGuardRecord("demo", "invocation", "gate", now, secondDeadline));

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        store.CompleteGuard(first);
        var remaining = await Assert.That(store.GetGuards("demo")).HasSingleItem();
        await Assert.That(remaining.DeadlineUtc).IsEqualTo(secondDeadline);

        store.CompleteGuard(second);
        await Assert.That(store.GetGuards("demo")).IsEmpty();

        store.CompleteGuard(second);
        store.CompleteGuard(null);
        await Assert.That(store.GetGuards("demo")).IsEmpty();
    }
}
