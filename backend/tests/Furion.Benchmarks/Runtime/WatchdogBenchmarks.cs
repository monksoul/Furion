// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Events;
using Furion.Watchdog;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Runtime;

/// <summary>
/// 插件看门狗守卫基准
/// </summary>
/// <remarks>
/// 看门狗指给插件调用加上最长等待时间的守卫，跑太久就判失败。
/// 被守卫的代码立刻返回，不触发超时分支。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class WatchdogBenchmarks
{
    /// <summary>
    /// 守卫最长等待时间，5 秒，测时不会超时
    /// </summary>
    private static readonly TimeSpan s_guardTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 基准用调用描述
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

    /// <summary>
    /// 观测存储
    /// </summary>
    private FurionWatchdogMonitorStore _store = default!;

    /// <summary>
    /// 观测绑定句柄
    /// </summary>
    private FurionWatchdogObservation.Handle _observation = default!;

    /// <summary>
    /// 并发守卫数，取值 1、8 或 32
    /// </summary>
    [Params(1, 8, 32)]
    public int Concurrency { get; set; }

    /// <summary>
    /// 基准开始前创建观测存储并绑定观测目标
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _store = new FurionWatchdogMonitorStore(new FurionWatchdogOptions());
        _observation = FurionWatchdogObservation.Attach(_store, new FurionEventBus(NullLogger<FurionEventBus>.Instance));
    }

    /// <summary>
    /// 基准结束后解绑观测
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _observation.Dispose();

    /// <summary>
    /// 并发跑一批立即完成的异步守卫
    /// </summary>
    /// <returns>完成的守卫数</returns>
    [Benchmark]
    public async Task<int> GuardAsync_Concurrent()
    {
        using var scope = _observation.BeginRequestScope();
        var tasks = new Task[Concurrency];
        for (var index = 0; index < tasks.Length; index++)
        {
            tasks[index] = FurionPluginWatchdog.GuardAsync(static _ => Task.CompletedTask, s_call);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return tasks.Length;
    }
}
