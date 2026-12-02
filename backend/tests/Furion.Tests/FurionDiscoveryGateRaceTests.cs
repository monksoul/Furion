// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 发现中枢装载读写闸的竞态测试
/// </summary>
/// <remarks>
/// 超时与授权同时发生时，闸不得只计占用而不发放凭据。
/// 每次竞态后都必须还能重新取得独占闸。
/// </remarks>
public sealed class FurionDiscoveryGateRaceTests
{
    /// <summary>
    /// 验证独占闸超时与授权竞态不会泄漏闸
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AcquireExclusive_TimeoutRacingWithGrant_DoesNotLeakGate(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 400; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var gate = new FurionDiscoveryGate();
            var shared = await gate.AcquireSharedAsync(TimeSpan.FromSeconds(5));
            await Assert.That(shared).IsNotNull();

            var timeout = attempt % 2 == 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(1);
            var waiters = new Task<IDisposable?>[8];
            for (var index = 0; index < waiters.Length; index++)
            {
                waiters[index] = gate.AcquireExclusiveAsync(timeout);
            }

            shared!.Dispose();

            var leases = await Task.WhenAll(waiters).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            foreach (var lease in leases)
            {
                lease?.Dispose();
            }

            using var verify = await gate.AcquireExclusiveAsync(TimeSpan.FromSeconds(1));
            await Assert.That(verify).IsNotNull()
                .Because($"attempt {attempt} left the discovery gate occupied without a lease.");
        }
    }

    /// <summary>
    /// 验证独占闸超时后不残留排队项、不阻塞新的共享闸
    /// </summary>
    /// <remarks>
    /// 等待超时的独占请求必须退出队列并清掉待独占标记，否则共享来源装载被无主请求阻断。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AcquireExclusive_AfterTimeout_DoesNotBlockNewSharedAcquire(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var gate = new FurionDiscoveryGate();
        var blocker = await gate.AcquireSharedAsync(TimeSpan.FromSeconds(5));
        await Assert.That(blocker).IsNotNull();

        var timedOut = await gate.AcquireExclusiveAsync(TimeSpan.FromMilliseconds(50));
        await Assert.That(timedOut).IsNull();

        using var shared = await gate.AcquireSharedAsync(TimeSpan.FromMilliseconds(500));
        await Assert.That(shared).IsNotNull()
            .Because("a timed-out exclusive waiter must leave no queued waiter or pending-exclusive flag behind.");
        blocker!.Dispose();
    }
}
