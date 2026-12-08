// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 规模链路的单进程执行缓存
/// </summary>
/// <remarks>
/// 容量矩阵与权威规模用例共用同一执行主体。
/// 同一进程内每个键只真正执行一次，其余调用复用耗时结果。
/// 只缓存成功执行的任务，执行抛错时移除缓存，该键可再次执行。
/// </remarks>
internal static class FurionScaleCoreRunner
{
    /// <summary>
    /// 按键缓存的执行任务
    /// </summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<TimeSpan>>> s_runs = new(StringComparer.Ordinal);

    /// <summary>
    /// 已真正执行的次数
    /// </summary>
    private static readonly ConcurrentDictionary<string, int> s_executions = new(StringComparer.Ordinal);

    /// <summary>
    /// 同一键在本进程内只执行一次并返回真实耗时
    /// </summary>
    /// <param name="key">执行主体键</param>
    /// <param name="body">执行主体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>首次执行的耗时，重复调用复用该耗时</returns>
    internal static async Task<TimeSpan> RunOnceAsync(string key, Func<CancellationToken, Task> body, CancellationToken cancellationToken)
    {
        var lazy = s_runs.GetOrAdd(key, _ => new Lazy<Task<TimeSpan>>(
            () => MeasureAsync(key, body, CancellationToken.None), LazyThreadSafetyMode.ExecutionAndPublication));
        return await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取指定键真正执行的次数
    /// </summary>
    /// <param name="key">执行主体键</param>
    /// <returns>真正执行次数</returns>
    internal static int ExecutionCount(string key) => s_executions.GetValueOrDefault(key);

    /// <summary>
    /// 计时执行一次主体，失败时移除缓存
    /// </summary>
    /// <param name="key">执行主体键</param>
    /// <param name="body">执行主体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次耗时</returns>
    private static async Task<TimeSpan> MeasureAsync(string key, Func<CancellationToken, Task> body, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            s_executions.AddOrUpdate(key, 1, static (_, current) => current + 1);
            await body(cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();
            return stopwatch.Elapsed;
        }
        catch
        {
            s_runs.TryRemove(key, out _);
            throw;
        }
    }
}
