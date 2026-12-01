// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Watchdog;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Runtime;

/// <summary>
/// hub 调用热路径基准
/// </summary>
/// <remarks>
/// hub 指宿主与插件之间的调用入口，插件方法都从这个口子进来。
/// 看门狗指给插件调用加上最长等待时间的守卫，跑太久就判失败。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class HubInvocationBenchmarks
{
    /// <summary>
    /// 调用最长等待时间，30 秒
    /// </summary>
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 基准用调用描述
    /// </summary>
    private static readonly FurionPluginGuardCall s_call = new(
        "acme-bench-plugin",
        FurionDefaults.WatchdogHubPhase,
        s_timeout,
        NullLogger.Instance,
        TimeProvider.System,
        CancellationToken: CancellationToken.None);

    /// <summary>
    /// 直接等待立刻返回的方法，作为对照基线
    /// </summary>
    /// <returns>方法返回值</returns>
    [Benchmark(Baseline = true)]
    public async Task<object?> DirectInvocation() => await FastInvocation().ConfigureAwait(false);

    /// <summary>
    /// 经看门狗限时包装后再等待同一个方法
    /// </summary>
    /// <returns>方法返回值</returns>
    [Benchmark]
    public async Task<object?> GuardedInvocation() =>
        await FurionPluginWatchdog.RunHubInvocationAsync(FastInvocation, s_call).ConfigureAwait(false);

    /// <summary>
    /// 对未完成任务做限时等待，单看这一项分配
    /// </summary>
    [Benchmark]
    public async Task WaitAsyncOnPendingTask()
    {
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bounded = completion.Task.WaitAsync(s_timeout, TimeProvider.System);
        completion.SetResult(null);
        await bounded.ConfigureAwait(false);
    }

    /// <summary>
    /// 对已完成任务做限时等待，不走超时路径
    /// </summary>
    [Benchmark]
    public async Task WaitAsyncOnCompletedTask() =>
        await Task.CompletedTask.WaitAsync(s_timeout, TimeProvider.System).ConfigureAwait(false);

    /// <summary>
    /// 立即完成的 hub 方法调用
    /// </summary>
    /// <returns>固定文本 pong</returns>
    private static Task<object?> FastInvocation() => Task.FromResult<object?>("pong");
}
