// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件装载上下文回收
/// </summary>
/// <remarks>
/// 同一时刻只允许一次回收，调用方异步等待。
/// 普通回收与压缩回收有最小间隔，间隔内请求返回上次结论。
/// 立即回收与释放文件前的补回收不受最小间隔限制。
/// </remarks>
internal static class FurionPluginUnloadCollection
{
    /// <summary>
    /// 回收串行门
    /// </summary>
    private static readonly SemaphoreSlim s_gate = new(1, 1);

    /// <summary>
    /// 上一次压缩回收的时间戳
    /// </summary>
    private static long s_lastCompactingTimestamp;

    /// <summary>
    /// 压缩回收最小间隔刻度，3 秒
    /// </summary>
    private static readonly long s_minCompactingIntervalTicks = (long)(Stopwatch.Frequency * 3.0);

    /// <summary>
    /// 最近一次压缩回收成功标记
    /// </summary>
    private static int s_lastCompactionSucceeded;

    /// <summary>
    /// 普通回收最小间隔刻度，1 秒
    /// </summary>
    private static readonly long s_minProbeIntervalTicks = Stopwatch.Frequency;

    /// <summary>
    /// 上一次普通回收的时间戳
    /// </summary>
    private static long s_lastProbeTimestamp;

    /// <summary>
    /// 最近一次普通回收成功标记
    /// </summary>
    private static int s_lastProbeSucceeded;

    /// <summary>
    /// 是否已有普通回收结论
    /// </summary>
    private static int s_hasProbeResult;

    /// <summary>
    /// 探测回收调用计数
    /// </summary>
    private static int s_probeCalls;

    /// <summary>
    /// 探测回收调用次数
    /// </summary>
    internal static int ProbeCallCount => Volatile.Read(ref s_probeCalls);

    /// <summary>
    /// 最小间隔内复用上次结论的探测计数
    /// </summary>
    private static int s_throttledProbes;

    /// <summary>
    /// 最小间隔内复用上次结论的探测次数
    /// </summary>
    internal static int ProbeThrottledCount => Volatile.Read(ref s_throttledProbes);

    /// <summary>
    /// 距上次真实回收被折叠的探测计数
    /// </summary>
    private static int s_probeFolds;

    /// <summary>
    /// 距上次真实回收被折叠的探测次数
    /// </summary>
    internal static int ProbeFoldedSinceLastRealProbe => Volatile.Read(ref s_probeFolds);

    /// <summary>
    /// 上一次真实回收前被折叠的探测计数
    /// </summary>
    private static int s_lastThrottleWindowFolded;

    /// <summary>
    /// 上一次真实回收前被折叠的探测次数
    /// </summary>
    internal static int LastThrottleWindowFolded => Volatile.Read(ref s_lastThrottleWindowFolded);

    /// <summary>
    /// 立即回收调用计数
    /// </summary>
    private static int s_immediateCalls;

    /// <summary>
    /// 立即回收调用次数
    /// </summary>
    internal static int ImmediateCallCount => Volatile.Read(ref s_immediateCalls);

    /// <summary>
    /// 重置立即回收计数
    /// </summary>
    internal static void ResetImmediateCallCount() => Interlocked.Exchange(ref s_immediateCalls, 0);

    /// <summary>
    /// 重置探测回收计数
    /// </summary>
    internal static void ResetProbeCallCount() => Interlocked.Exchange(ref s_probeCalls, 0);

    /// <summary>
    /// 把上次普通回收时间回拨到最小间隔外
    /// </summary>
    internal static void ExpireProbeThrottleForTest()
        => Interlocked.Exchange(ref s_lastProbeTimestamp, Stopwatch.GetTimestamp() - s_minProbeIntervalTicks - 1);

    /// <summary>
    /// 重置普通回收的节流状态与计数
    /// </summary>
    internal static void ResetProbeThrottle()
    {
        Interlocked.Exchange(ref s_hasProbeResult, 0);
        Interlocked.Exchange(ref s_lastProbeSucceeded, 0);
        Interlocked.Exchange(ref s_lastProbeTimestamp, 0);
        Interlocked.Exchange(ref s_throttledProbes, 0);
        Interlocked.Exchange(ref s_probeFolds, 0);
        Interlocked.Exchange(ref s_lastThrottleWindowFolded, 0);
    }

    /// <summary>
    /// 当前在飞的终结器等待任务
    /// </summary>
    private static Task? s_finalizerWait;

    /// <summary>
    /// 在飞等待任务的保护锁
    /// </summary>
    private static readonly Lock s_finalizerWaitLock = new();

    /// <summary>
    /// 终结器等待启动计数
    /// </summary>
    private static int s_finalizerWaitSpawns;

    /// <summary>
    /// 终结器等待启动次数
    /// </summary>
    internal static int FinalizerWaitSpawnCount => Volatile.Read(ref s_finalizerWaitSpawns);

    /// <summary>
    /// 重置终结器等待启动次数
    /// </summary>
    internal static void ResetFinalizerWaitSpawnCount() => Interlocked.Exchange(ref s_finalizerWaitSpawns, 0);

    /// <summary>
    /// 终结器等待上限，5 秒
    /// </summary>
    private static readonly TimeSpan s_finalizerWaitTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 单次回收排队等待上限，5 秒
    /// </summary>
    private static readonly TimeSpan s_collectWaitTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 压缩回收尝试计数
    /// </summary>
    private static int s_compactionAttempts;

    /// <summary>
    /// 压缩回收尝试次数
    /// </summary>
    internal static int CompactionAttemptCount => Volatile.Read(ref s_compactionAttempts);

    /// <summary>
    /// 重置压缩回收尝试次数
    /// </summary>
    internal static void ResetCompactionAttemptCount() => Interlocked.Exchange(ref s_compactionAttempts, 0);

    /// <summary>
    /// 强制完整回收，必要时压缩大对象堆
    /// </summary>
    /// <remarks>
    /// 文件仍锁定时调用。
    /// 最小间隔内的重复请求返回上次结论。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器结果，真表示限期内跑完</returns>
    public static async ValueTask<bool> CollectWithCompactionAsync(CancellationToken cancellationToken = default)
    {
        if (Stopwatch.GetTimestamp() - Volatile.Read(ref s_lastCompactingTimestamp) < s_minCompactingIntervalTicks)
        {
            return Volatile.Read(ref s_lastCompactionSucceeded) != 0;
        }

        try
        {
            if (!await s_gate.WaitAsync(s_collectWaitTimeout, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            var now = Stopwatch.GetTimestamp();
            if (now - Volatile.Read(ref s_lastCompactingTimestamp) < s_minCompactingIntervalTicks)
            {
                return Volatile.Read(ref s_lastCompactionSucceeded) != 0;
            }

            var succeeded = await Task.Run(() => CollectProbeAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            if (!succeeded)
            {
                Interlocked.Increment(ref s_compactionAttempts);
                succeeded = await Task.Run(() => CollectCompactingAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            }

            Interlocked.Exchange(ref s_lastCompactingTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref s_lastCompactionSucceeded, succeeded ? 1 : 0);
            return succeeded;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            s_gate.Release();
        }
    }

    /// <summary>
    /// 探测装载上下文是否回收时执行一次有界回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器结果，真表示限期内跑完</returns>
    public static ValueTask<bool> CollectForProbeAsync(CancellationToken cancellationToken = default)
        => CollectForProbeAsync(s_collectWaitTimeout, cancellationToken: cancellationToken);

    /// <summary>
    /// 探测装载上下文是否回收，指定排队上限
    /// </summary>
    /// <remarks>
    /// 最小间隔内复用上次结论，首次探测不受节流。
    /// </remarks>
    /// <param name="waitTimeout">排队等待上限</param>
    /// <param name="bypassThrottle">为真时忽略最小间隔立即回收，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器结果，真表示限期内跑完</returns>
    public static async ValueTask<bool> CollectForProbeAsync(TimeSpan waitTimeout, bool bypassThrottle = false, CancellationToken cancellationToken = default)
        => (await CollectForProbeCoreAsync(waitTimeout, bypassThrottle, cancellationToken).ConfigureAwait(false)).Succeeded;

    /// <summary>
    /// 回收确认器的首次探测结果
    /// </summary>
    /// <param name="waitTimeout">排队等待上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>采集结果与节流状态</returns>
    internal static ValueTask<FurionProbeCollectionOutcome> CollectForReclaimProbeAsync(
        TimeSpan waitTimeout,
        CancellationToken cancellationToken = default)
        => CollectForProbeCoreAsync(waitTimeout, bypassThrottle: false, cancellationToken);

    /// <summary>
    /// 执行一次受节流控制的普通探测
    /// </summary>
    /// <param name="waitTimeout">排队等待上限</param>
    /// <param name="bypassThrottle">是否忽略最小间隔</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>采集结果与节流状态</returns>
    private static async ValueTask<FurionProbeCollectionOutcome> CollectForProbeCoreAsync(
        TimeSpan waitTimeout,
        bool bypassThrottle,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref s_probeCalls);
        try
        {
            if (!await s_gate.WaitAsync(waitTimeout, cancellationToken).ConfigureAwait(false))
            {
                return new FurionProbeCollectionOutcome(false, false);
            }
        }
        catch (OperationCanceledException)
        {
            return new FurionProbeCollectionOutcome(false, false);
        }

        try
        {
            if (!bypassThrottle
                && Volatile.Read(ref s_hasProbeResult) != 0
                && Stopwatch.GetTimestamp() - Volatile.Read(ref s_lastProbeTimestamp) < s_minProbeIntervalTicks)
            {
                Interlocked.Increment(ref s_throttledProbes);
                Interlocked.Increment(ref s_probeFolds);
                return new FurionProbeCollectionOutcome(Volatile.Read(ref s_lastProbeSucceeded) != 0, true);
            }

            var folded = Interlocked.Exchange(ref s_probeFolds, 0);
            Volatile.Write(ref s_lastThrottleWindowFolded, folded);
            var succeeded = await Task.Run(() => CollectProbeAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            Interlocked.Exchange(ref s_lastProbeTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref s_lastProbeSucceeded, succeeded ? 1 : 0);
            Volatile.Write(ref s_hasProbeResult, 1);
            return new FurionProbeCollectionOutcome(succeeded, false);
        }
        catch (OperationCanceledException)
        {
            return new FurionProbeCollectionOutcome(false, false);
        }
        finally
        {
            s_gate.Release();
        }
    }

    /// <summary>
    /// 立即执行一次完整回收，不受最小间隔节流
    /// </summary>
    /// <remarks>
    /// 并发调用排队执行，排队超时或取消返回假。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器在限期内跑完返回真，其余返回假</returns>
    public static async ValueTask<bool> CollectImmediateAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref s_immediateCalls);
        return await RunAsync(CollectCompactingAsync, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 释放装载上下文文件映射前补一次普通回收
    /// </summary>
    /// <remarks>
    /// 不受最小间隔限制。
    /// 排队超时或取消返回假。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器在限期内跑完返回真，其余返回假</returns>
    internal static async ValueTask<bool> CollectForFileReleaseAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await s_gate.WaitAsync(s_collectWaitTimeout, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            bool succeeded;
            try
            {
                succeeded = await Task.Run(() => CollectProbeAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return false;
            }

            Interlocked.Exchange(ref s_lastProbeTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref s_lastProbeSucceeded, succeeded ? 1 : 0);
            Volatile.Write(ref s_hasProbeResult, 1);
            return succeeded;
        }
        finally
        {
            s_gate.Release();
        }
    }

    /// <summary>
    /// 在串行门内执行一次回收
    /// </summary>
    /// <param name="work">回收动作</param>
    /// <param name="waitTimeout">排队等待上限，默认空表示 5 秒</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>回收结果，排队超时或取消返回假</returns>
    private static async ValueTask<bool> RunAsync(Func<CancellationToken, Task<bool>> work, TimeSpan? waitTimeout = null, CancellationToken cancellationToken = default)
    {
        var timeout = waitTimeout ?? s_collectWaitTimeout;
        try
        {
            if (!await s_gate.WaitAsync(timeout, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            s_gate.Release();
        }
    }

    /// <summary>
    /// 压缩大对象堆并等待终结器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器在限期内跑完返回真</returns>
    private static async Task<bool> CollectCompactingAsync(CancellationToken cancellationToken)
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        return await WaitForFinalizersAsync(s_finalizerWaitTimeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 两轮非压缩回收并等待第一轮终结器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>终结器在限期内跑完返回真</returns>
    private static async Task<bool> CollectProbeAsync(CancellationToken cancellationToken)
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        var finalized = await WaitForFinalizersAsync(s_finalizerWaitTimeout, cancellationToken).ConfigureAwait(false);
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        return finalized;
    }

    /// <summary>
    /// 等待终结器跑完
    /// </summary>
    /// <remarks>
    /// 超时只放弃本次等待，不影响其他调用方。
    /// 终结器挂死时按上限返回，由调用方按待重启处理。
    /// </remarks>
    /// <param name="timeout">等待上限，非负，零表示不等待</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>限期内跑完返回真，超期或取消返回假</returns>
    /// <exception cref="ArgumentOutOfRangeException">等待上限为负数时抛出</exception>
    internal static async ValueTask<bool> WaitForFinalizersAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero);
        if (timeout == TimeSpan.Zero)
        {
            return false;
        }

        try
        {
            await GetOrStartFinalizerWait().WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// 取或启动唯一的终结器等待任务
    /// </summary>
    /// <remarks>
    /// 等待任务不可取消，取消只影响调用方的等待。
    /// </remarks>
    private static Task GetOrStartFinalizerWait()
    {
        lock (s_finalizerWaitLock)
        {
            if (s_finalizerWait is null || s_finalizerWait.IsCompleted)
            {
                Interlocked.Increment(ref s_finalizerWaitSpawns);
                s_finalizerWait = Task.Run(GC.WaitForPendingFinalizers);
            }

            return s_finalizerWait;
        }
    }
}

/// <summary>
/// 一次普通回收探测的结果
/// </summary>
/// <param name="Succeeded">终结器等待是否完成</param>
/// <param name="Throttled">是否复用了节流窗口且未实际回收</param>
internal readonly record struct FurionProbeCollectionOutcome(bool Succeeded, bool Throttled);
