// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 卸载回收节流与终结器等待测试
/// </summary>
/// <remarks>
/// 大量插件同时卸载时会为每个插件登记一次后台回收。
/// 压缩回收请求必须按最小间隔合并，不能堆积在节流窗口上争抢线程。
/// </remarks>
public sealed class FurionPluginUnloadCollectionTests
{
    /// <summary>
    /// 节流窗口内的并发压缩回收请求在有限时间内返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CollectWithCompaction_ThrottledConcurrentCalls_ReturnWithinBudget(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();

        await Task.WhenAll(Enumerable.Range(0, 64).Select(async _ =>
        {
            for (var index = 0; index < 256; index++)
            {
                await FurionPluginUnloadCollection.CollectWithCompactionAsync(cancellationToken);
            }
        }));

        var elapsed = Stopwatch.GetElapsedTime(started);
        await Assert.That(elapsed < TimeSpan.FromSeconds(20)).IsTrue().Because($"Throttled compaction requests should return quickly, but took {elapsed}.");
    }

    /// <summary>
    /// 终结器等待在限期内返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WaitForFinalizers_WithoutPendingFinalizers_ReturnsWithinLimit(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();

        await Assert.That(await FurionPluginUnloadCollection.WaitForFinalizersAsync(TimeSpan.FromSeconds(5), cancellationToken)).IsTrue();
        await Assert.That(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(5)).IsTrue();
    }

    /// <summary>
    /// 验证一次等待超时后仍可再次等待，不被旧等待标志锁死
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WaitForFinalizers_AfterTimeout_CanWaitAgain(CancellationToken cancellationToken)
    {
        CreateSlowFinalizer();
        GC.Collect();

        await Assert.That(await FurionPluginUnloadCollection.WaitForFinalizersAsync(TimeSpan.FromMilliseconds(20), cancellationToken)).IsFalse();
        await Assert.That(await FurionPluginUnloadCollection.WaitForFinalizersAsync(TimeSpan.FromSeconds(5), cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 反复超时不会每次新起一个阻塞线程等待终结器
    /// </summary>
    /// <remarks>
    /// 终结器挂死时，每次探测都新起线程等待会让阻塞线程无限累积。
    /// 同一时刻只允许一个在飞等待，超时只放弃本次等待。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RepeatedTimedOutWaits_DoNotAccumulateBlockedThreads(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetFinalizerWaitSpawnCount();
        CreateBlockingFinalizer();
        GC.Collect();

        for (var index = 0; index < 5; index++)
        {
            await Assert.That(await FurionPluginUnloadCollection.WaitForFinalizersAsync(TimeSpan.FromMilliseconds(20), cancellationToken)).IsFalse();
        }

        await Assert.That(FurionPluginUnloadCollection.FinalizerWaitSpawnCount).IsEqualTo(1)
            .Because("timed-out finalizer waits must share one in-flight wait instead of spawning a blocked thread each time.");

        BlockingFinalizer.Gate.Set();
        await Assert.That(await FurionPluginUnloadCollection.WaitForFinalizersAsync(TimeSpan.FromSeconds(5), cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 创建带阻塞终结器的对象并立即放弃引用
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CreateBlockingFinalizer() => _ = new BlockingFinalizer();

    /// <summary>
    /// 终结器阻塞到测试放行的测试对象
    /// </summary>
    private sealed class BlockingFinalizer
    {
        /// <summary>
        /// 放行终结器的门
        /// </summary>
        public static readonly ManualResetEventSlim Gate = new(false);

        /// <summary>
        /// 终结器阻塞到测试放行，模拟插件终结器挂死
        /// </summary>
        ~BlockingFinalizer() => _ = Gate.Wait(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// 创建带慢终结器的对象并立即放弃引用
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CreateSlowFinalizer() => _ = new SlowFinalizer();

    /// <summary>
    /// 终结器阻塞一段时间的测试对象
    /// </summary>
    private sealed class SlowFinalizer
    {
        /// <summary>
        /// 终结器阻塞一段时间，模拟插件终结器挂住
        /// </summary>
        ~SlowFinalizer() => _ = new ManualResetEventSlim(false).Wait(TimeSpan.FromMilliseconds(500));
    }
}
