// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Watchdog;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Runtime;

/// <summary>
/// hub 调用热路径基准，测包装与限时等待本身的开销
/// </summary>
/// <remarks>
/// hub 指宿主与插件之间的调用入口，插件方法都从这个口子进来。
/// 热路径指正常路径，这里只测包装与限时等待本身的开销。
/// 看门狗指给插件调用加上最长等待时间的守卫，跑太久就判失败。
/// 被调方法立刻返回，不会触发超时。
/// 基准还单测 Task.WaitAsync 在未完成任务上的分配，看每次调用会不会新建取消源与定时器。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class HubInvocationBenchmarks
{
    /// <summary>
    /// 调用最长等待时间，与生产默认档同量级，测时不会触发超时
    /// </summary>
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 基准用的调用描述，含插件标识、阶段、限时与日志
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
    /// 对尚未完成的任务做限时等待，单独看这一项的分配
    /// </summary>
    /// <returns>完成任务</returns>
    [Benchmark]
    public async Task WaitAsyncOnPendingTask()
    {
        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bounded = completion.Task.WaitAsync(s_timeout, TimeProvider.System);
        completion.SetResult(null);
        await bounded.ConfigureAwait(false);
    }

    /// <summary>
    /// 对已完成的任务做限时等待，走不挂超时的快路径
    /// </summary>
    /// <returns>完成任务</returns>
    [Benchmark]
    public async Task WaitAsyncOnCompletedTask() =>
        await Task.CompletedTask.WaitAsync(s_timeout, TimeProvider.System).ConfigureAwait(false);

    /// <summary>
    /// 立即完成的 hub 方法调用
    /// </summary>
    /// <returns>固定文本 pong</returns>
    private static Task<object?> FastInvocation() => Task.FromResult<object?>("pong");
}
