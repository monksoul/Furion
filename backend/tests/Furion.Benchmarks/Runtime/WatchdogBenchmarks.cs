// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Watchdog;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Runtime;

/// <summary>
/// 插件看门狗守卫基准，测守卫加在调用上要花多少开销
/// </summary>
/// <remarks>
/// 看门狗指给插件调用加上最长等待时间的守卫，跑太久就判失败，宿主不被拖住。
/// 测同步、异步与整段生命周期三类守卫调用的开销。
/// 被守卫的代码立刻返回，不触发超时分支，测到的都是守卫本身的开销。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class WatchdogBenchmarks
{
    /// <summary>
    /// 同步守卫的最长等待时间，取值足够大，测时不会超时
    /// </summary>
    private static readonly TimeSpan s_guardTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 基准用的调用描述，含插件标识、阶段、限时与日志
    /// </summary>
    private static readonly FurionPluginGuardCall s_call = new(
        "acme-bench-plugin",
        FurionDefaults.WatchdogInvocationPhase,
        s_guardTimeout,
        NullLogger.Instance,
        TimeProvider.System,
        CancellationToken: CancellationToken.None);

    /// <summary>
    /// 守卫一次立即完成的同步调用
    /// </summary>
    /// <returns>守卫状态码</returns>
    [Benchmark(Baseline = true)]
    public int GuardBlocking() => (int)FurionPluginWatchdog.GuardBlocking(static () => { }, s_call).Status;

    /// <summary>
    /// 守卫一次立即完成的异步调用
    /// </summary>
    /// <returns>守卫状态码</returns>
    [Benchmark]
    public async Task<int> GuardAsync() =>
        (int)(await FurionPluginWatchdog.GuardAsync(static _ => Task.CompletedTask, s_call).ConfigureAwait(false)).Status;

    /// <summary>
    /// 跑一次立即完成的插件启动与停止
    /// </summary>
    /// <returns>完成任务</returns>
    [Benchmark]
    public Task RunLifecycleAsync() =>
        FurionPluginWatchdog.RunLifecycleAsync(
            static _ => Task.CompletedTask,
            s_guardTimeout,
            "acme-bench-plugin",
            FurionDefaults.WatchdogStartupPhase,
            NullLogger.Instance,
            TimeProvider.System,
            CancellationToken.None);
}
