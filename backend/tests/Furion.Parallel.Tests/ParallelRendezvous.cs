// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Parallel.Tests;

/// <summary>
/// 同测试类并行会合点
/// </summary>
/// <remarks>
/// 两个用例各自到达后同时放行，任一方未并行执行会在 10 秒后失败。
/// </remarks>
internal static class ParallelRendezvous
{
    /// <summary>
    /// 同测试类双方的锁
    /// </summary>
    private static readonly Lock s_gate = new();

    /// <summary>
    /// 同测试类双方到达信号，复位后为空
    /// </summary>
    private static TaskCompletionSource<bool>? s_bothArrived;

    /// <summary>
    /// 同测试类已到达方数
    /// </summary>
    private static int s_arrived;

    /// <summary>
    /// 同测试类单次到达方数
    /// </summary>
    private static int s_roundSize;

    /// <summary>
    /// 跨测试类双方的锁
    /// </summary>
    private static readonly Lock s_crossClassGate = new();

    /// <summary>
    /// 跨测试类双方到达信号，复位后为空
    /// </summary>
    private static TaskCompletionSource<bool>? s_crossClassBothArrived;

    /// <summary>
    /// 跨测试类已到达方数
    /// </summary>
    private static int s_crossClassArrived;

    /// <summary>
    /// 跨测试类单次到达方数
    /// </summary>
    private static int s_crossClassRoundSize;

    /// <summary>
    /// 到达并等待另一测试类的一方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次已到达方数</returns>
    /// <exception cref="TimeoutException">10 秒内另一测试类未到达时抛出</exception>
    internal static async Task<int> ArriveCrossClassAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource<bool> rendezvous;
        lock (s_crossClassGate)
        {
            s_crossClassBothArrived ??= CreateSignal();
            rendezvous = s_crossClassBothArrived;
            if (++s_crossClassArrived >= 2)
            {
                s_crossClassRoundSize = Volatile.Read(ref s_crossClassArrived);
                rendezvous.TrySetResult(true);
            }
        }

        try
        {
            await rendezvous.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return Volatile.Read(ref s_crossClassRoundSize);
        }
        finally
        {
            lock (s_crossClassGate)
            {
                if (--s_crossClassArrived == 0)
                {
                    s_crossClassRoundSize = 0;
                    s_crossClassBothArrived = null;
                }
            }
        }
    }

    /// <summary>
    /// 到达并等待另一方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次已到达方数</returns>
    /// <exception cref="TimeoutException">10 秒内另一方未到达时抛出</exception>
    internal static async Task<int> ArriveAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource<bool> rendezvous;
        lock (s_gate)
        {
            s_bothArrived ??= CreateSignal();
            rendezvous = s_bothArrived;
            if (++s_arrived >= 2)
            {
                s_roundSize = Volatile.Read(ref s_arrived);
                rendezvous.TrySetResult(true);
            }
        }

        try
        {
            await rendezvous.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return Volatile.Read(ref s_roundSize);
        }
        finally
        {
            lock (s_gate)
            {
                if (--s_arrived == 0)
                {
                    s_roundSize = 0;
                    s_bothArrived = null;
                }
            }
        }
    }

    /// <summary>
    /// 创建异步放行的到达信号
    /// </summary>
    /// <returns>新的到达信号</returns>
    private static TaskCompletionSource<bool> CreateSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
