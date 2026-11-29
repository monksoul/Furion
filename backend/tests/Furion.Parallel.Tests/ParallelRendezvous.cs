// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Parallel.Tests;

/// <summary>
/// 跨测试类并行会合点
/// </summary>
/// <remarks>
/// 同一个测试类内的两个用例各自到达后同时放行，任一方未并行执行就会等到上限后失败。
/// 上限用于把并行度缺失变成明确失败而不是挂起。
/// </remarks>
internal static class ParallelRendezvous
{
    /// <summary>
    /// 双方到达后完成
    /// </summary>
    private static readonly TaskCompletionSource<bool> s_bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 已到达方数
    /// </summary>
    private static int s_arrived;

    /// <summary>
    /// 到达并等待另一方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会合完成后返回已到达方数</returns>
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
