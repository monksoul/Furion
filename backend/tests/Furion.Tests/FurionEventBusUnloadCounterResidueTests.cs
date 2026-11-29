// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections;

namespace Furion.Tests;

/// <summary>
/// 插件卸载后在途投递不重建计数条目的测试
/// </summary>
/// <remarks>
/// 卸载删除计数后，已取快照、执行中的投递到达完成分支时直接丢弃计数，不重建残留条目。
/// 等待用信号同步，不睡眠不轮询。
/// </remarks>
public sealed class FurionEventBusUnloadCounterResidueTests
{
    /// <summary>
    /// 验证卸载与在途投递竞态后计数表无残留键
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InFlightCompletion_AfterRemoveAll_DoesNotRecreateCounter(CancellationToken cancellationToken)
    {
        using var context = new EventTestContext();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Bus.Subscribe<string>(async (_, _) =>
        {
            started.TrySetResult();
            await gate.Task;
        }, "demo");

        var delivery = context.Bus.PublishFromAsync(typeof(string), "payload", null, null, "demo", cancellationToken: cancellationToken);
        await TestWait.WaitUntilAsync(() => started.Task.IsCompleted, TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(CounterKeys(context.Bus)).Contains("demo");

        await context.Bus.RemoveAllAsync("demo");
        await Assert.That(CounterKeys(context.Bus)).DoesNotContain("demo");

        gate.TrySetResult();
        await delivery;

        await Assert.That(CounterKeys(context.Bus)).DoesNotContain("demo");
    }

    /// <summary>
    /// 串行投递时，排在后面、尚未执行的订阅在 RemoveAll 之后才被调用，也不重建计数条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PendingNextSubscription_AfterRemoveAll_DoesNotRecreateCounter(CancellationToken cancellationToken)
    {
        using var context = new EventTestContext();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Bus.Subscribe<string>(async (_, _) =>
        {
            firstStarted.TrySetResult();
            await gate.Task;
        }, "demo");
        context.Bus.Subscribe<string>((_, _) =>
        {
            secondRan.TrySetResult();
            return Task.CompletedTask;
        }, "demo");

        var delivery = context.Bus.PublishFromAsync(typeof(string), "payload", null, null, "demo", concurrent: false, cancellationToken: cancellationToken);
        await TestWait.WaitUntilAsync(() => firstStarted.Task.IsCompleted, TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(CounterKeys(context.Bus)).Contains("demo");

        await context.Bus.RemoveAllAsync("demo");
        await Assert.That(CounterKeys(context.Bus)).DoesNotContain("demo");

        gate.TrySetResult();
        await delivery;
        await TestWait.WaitUntilAsync(() => secondRan.Task.IsCompleted, TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(CounterKeys(context.Bus)).DoesNotContain("demo");
    }

    /// <summary>
    /// 读取计数表的全部归属键
    /// </summary>
    /// <param name="bus">事件总线</param>
    /// <returns>归属键集合</returns>
    private static IReadOnlyCollection<string> CounterKeys(FurionEventBus bus)
    {
        var field = typeof(FurionEventBus).GetField("_counters", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return ((IDictionary)field.GetValue(bus)!).Keys.Cast<string>().ToArray();
    }
}
