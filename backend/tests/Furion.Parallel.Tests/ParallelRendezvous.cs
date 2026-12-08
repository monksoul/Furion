// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Parallel.Tests;

/// <summary>
/// 同测试类并行会合点
/// </summary>
/// <remarks>
/// 同一个测试类内的两个用例各自到达后同时放行，任一方未并行执行就会在 10 秒后失败。
/// 上限让并行度缺失变成明确失败而不是挂起。
/// </remarks>
internal static class ParallelRendezvous
{
    /// <summary>
    /// 双方到达后放行
    /// </summary>
    private static readonly TaskCompletionSource<bool> s_bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 已到达方数
    /// </summary>
    private static int s_arrived;

    /// <summary>
    /// 跨测试类双方到达后放行
    /// </summary>
    private static readonly TaskCompletionSource<bool> s_crossClassBothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 跨测试类已到达方数
    /// </summary>
    private static int s_crossClassArrived;

    /// <summary>
    /// 到达并等待另一测试类的一方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会合后已到达方数</returns>
    /// <exception cref="TimeoutException">10 秒内另一测试类未到达时抛出</exception>
    internal static async Task<int> ArriveCrossClassAsync(CancellationToken cancellationToken)
    {
        var arrived = Interlocked.Increment(ref s_crossClassArrived);
        if (arrived >= 2)
        {
            s_crossClassBothArrived.TrySetResult(true);
        }

        await s_crossClassBothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        return Volatile.Read(ref s_crossClassArrived);
    }

    /// <summary>
    /// 到达并等待另一方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会合后已到达方数</returns>
    /// <exception cref="TimeoutException">10 秒内另一方未到达时抛出</exception>
    internal static async Task<int> ArriveAsync(CancellationToken cancellationToken)
    {
        var arrived = Interlocked.Increment(ref s_arrived);
        if (arrived >= 2)
        {
            s_bothArrived.TrySetResult(true);
        }

        await s_bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        return Volatile.Read(ref s_arrived);
    }
}
