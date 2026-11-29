// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 万级数据量性能场景的总入口
/// </summary>
/// <remarks>
/// 共六个场景，覆盖事件总线、在途请求登记、并发发布延迟、空闲 CPU、装载上下文回收与故障注入。
/// ALC 即可回收程序集加载上下文，负责装载和卸载插件程序集。
/// 每个场景报告总耗时、每秒处理量、各代 GC 次数与结束后仍占着的内存。
/// 订阅没清空、请求没取消干净或内存涨超上限，整个运行判为失败。
/// </remarks>
internal static class ScaleScenarios
{
    /// <summary>
    /// 运行全部规模场景
    /// </summary>
    /// <param name="args">规模参数，写法 --events=100000，缺省用内置规模</param>
    public static void Run(string[] args)
    {
        var options = ScaleOptions.Parse(args);
        var baselinePath = ReadPathOption(args, "baseline");
        var resultsPath = ReadPathOption(args, "results");
        var enforceBaseline = args.Any(static arg => string.Equals(arg, "--enforce", StringComparison.Ordinal));
        var results = new List<ScaleResult>
        {
            Guard(ScaleScenarioNames.EventBus, () => EventBus(options)),
            Guard(ScaleScenarioNames.RequestTracker, () => RequestTracker(options)),
            Guard(ScaleScenarioNames.ConcurrencyLatency, () => ConcurrencyLatency(options).GetAwaiter().GetResult()),
            Guard(ScaleScenarioNames.IdleCpu, () => IdleCpu(options)),
            Guard(ScaleScenarioNames.AlcRecycling, () => AlcRecyclingScale.Run(options)),
            Guard(ScaleScenarioNames.FaultInjectionLatency, () => FaultInjectionLatencyScale.Run(options).GetAwaiter().GetResult()),
        };

        Print(results);
        var baselinePassed = ScaleBaseline.Compare(results, baselinePath, resultsPath, enforceBaseline);

        if (results.Any(static result => !result.Passed))
        {
            Console.Error.WriteLine("SCALE_FAILED: one or more scale assertions did not return to zero.");
            Environment.ExitCode = 1;
        }
        else if (!baselinePassed)
        {
            Environment.ExitCode = 1;
        }
        else
        {
            Console.WriteLine("SCALE_OK");
        }
    }

    /// <summary>
    /// 运行一个场景，异常时产出一行失败结果并继续后续场景
    /// </summary>
    /// <remarks>
    /// 单个场景崩溃不影响整份报告，失败场景以未通过记入结果。
    /// 场景未自行采集分配量时按整进程分配量补齐，异步场景也覆盖到。
    /// </remarks>
    /// <param name="name">场景名</param>
    /// <param name="scenario">场景执行委托</param>
    /// <returns>场景结果，异常时为一律未通过的占位结果</returns>
    private static ScaleResult Guard(string name, Func<ScaleResult> scenario)
    {
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        try
        {
            var result = scenario();
            return result.AllocatedBytes is null
                ? result with { AllocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore }
                : result;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SCALE_SCENARIO_FAILED {name}: {exception.GetType().Name}: {exception.Message}");
            return new ScaleResult(name, 0, TimeSpan.Zero, 0, 0, 0, 0, 0, null, false);
        }
    }

    /// <summary>
    /// 读取形如 --name=value 的文本参数
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <param name="name">参数名</param>
    /// <returns>参数值，未出现时为空</returns>
    private static string? ReadPathOption(string[] args, string name)
    {
        var prefix = "--" + name + "=";
        foreach (var arg in args)
        {
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && arg.Length > prefix.Length)
            {
                return arg[prefix.Length..];
            }
        }

        return null;
    }

    /// <summary>
    /// 事件总线订阅大量处理器后广播和定向发布，结束后订阅全部清空
    /// </summary>
    /// <param name="options">规模参数</param>
    /// <returns>测量结果</returns>
    private static ScaleResult EventBus(ScaleOptions options)
    {
        using var measurement = ScaleMeasurement.Start();
        var buffer = new FurionEventBuffer(10000);
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, eventBuffer: buffer);
        var delivered = 0;

        for (var index = 0; index < options.Events; index++)
        {
            bus.Subscribe<ScaleEvent>((_, _) =>
            {
                Interlocked.Increment(ref delivered);
                return Task.CompletedTask;
            }, "scale-plugin");
        }

        bus.PublishAsync(new ScaleEvent(1), CancellationToken.None).Wait();
        var single = bus.Subscribe<ScaleEvent>((_, _) =>
        {
            Interlocked.Increment(ref delivered);
            return Task.CompletedTask;
        }, "scale-loop");

        for (var index = 0; index < options.Publishes; index++)
        {
            bus.PublishToAsync("scale-loop", new ScaleEvent(index), CancellationToken.None).Wait();
        }

        single.Dispose();
        bus.RemoveAllAsync("scale-plugin").GetAwaiter().GetResult();

        var expected = options.Events + options.Publishes;
        var actual = Volatile.Read(ref delivered);
        var remaining = bus.SubscriptionCount();
        if (remaining != 0 || actual != expected)
        {
            Console.Error.WriteLine($"DIAG event-bus delivered={actual}/{expected} remainingSubscriptions={remaining}");
        }

        measurement.Items = expected;
        measurement.Passed = remaining == 0 && actual == expected;
        return measurement.Finish(ScaleScenarioNames.EventBus);
    }

    /// <summary>
    /// 登记大量在途请求后整组取消，第二次取消应返回零
    /// </summary>
    /// <param name="options">规模参数</param>
    /// <returns>测量结果</returns>
    private static ScaleResult RequestTracker(ScaleOptions options)
    {
        using var measurement = ScaleMeasurement.Start();
        var tracker = new FurionPluginRequestTracker();
        var context = new DefaultHttpContext();

        for (var index = 0; index < options.Requests; index++)
        {
            tracker.Register("scale-plugin", context);
        }

        var canceled = tracker.CancelAll("scale-plugin");
        var canceledAgain = tracker.CancelAll("scale-plugin");

        measurement.Items = options.Requests;
        measurement.Passed = canceled == options.Requests && canceledAgain == 0;
        return measurement.Finish(ScaleScenarioNames.RequestTracker);
    }

    /// <summary>
    /// 多线程并发发布事件，统计每次发布的 P50 P95 P99 延迟，结束后订阅全部清空
    /// </summary>
    /// <param name="options">规模参数</param>
    /// <returns>测量结果</returns>
    private static async Task<ScaleResult> ConcurrencyLatency(ScaleOptions options)
    {
        using var measurement = ScaleMeasurement.Start();
        var buffer = new FurionEventBuffer(10000);
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, eventBuffer: buffer);
        const int subscribers = 8;
        var delivered = 0;
        for (var index = 0; index < subscribers; index++)
        {
            bus.Subscribe<ScaleEvent>((_, _) =>
            {
                Interlocked.Increment(ref delivered);
                return Task.CompletedTask;
            }, "latency-plugin");
        }

        const int workers = 8;
        var perWorker = Math.Max(1, options.Publishes / workers);
        var latencies = new ConcurrentQueue<double>();
        var tasks = new Task[workers];
        for (var worker = 0; worker < workers; worker++)
        {
            tasks[worker] = Task.Run(async () =>
            {
                for (var index = 0; index < perWorker; index++)
                {
                    var sw = Stopwatch.StartNew();
                    await bus.PublishAsync(new ScaleEvent(index), CancellationToken.None);
                    sw.Stop();
                    latencies.Enqueue(sw.Elapsed.TotalMilliseconds);
                }
            });
        }

        await Task.WhenAll(tasks);
        bus.RemoveAllAsync("latency-plugin").GetAwaiter().GetResult();

        var sorted = latencies.ToArray();
        Array.Sort(sorted);
        var expected = perWorker * workers * subscribers;
        var remaining = bus.SubscriptionCount();

        measurement.Items = sorted.Length;
        measurement.Passed = remaining == 0 && Volatile.Read(ref delivered) == expected;
        var result = measurement.Finish(ScaleScenarioNames.ConcurrencyLatency);
        return result with
        {
            P50Ms = Percentile(sorted, 0.50),
            P95Ms = Percentile(sorted, 0.95),
            P99Ms = Percentile(sorted, 0.99)
        };
    }

    /// <summary>
    /// 计算有序样本的分位值
    /// </summary>
    /// <param name="sorted">已升序排序的样本</param>
    /// <param name="percentile">分位系数，零到一</param>
    /// <returns>分位毫秒值</returns>
    private static double Percentile(double[] sorted, double percentile)
    {
        if (sorted.Length == 0)
        {
            return 0;
        }

        var index = (int)Math.Ceiling(percentile * sorted.Length) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }

    /// <summary>
    /// 采样空闲时进程的 CPU 占用占比
    /// </summary>
    /// <remarks>
    /// 空闲时 CPU 占比应接近零，超过一成说明后台线程在空转。
    /// </remarks>
    /// <param name="options">规模参数</param>
    /// <returns>测量结果</returns>
    private static ScaleResult IdleCpu(ScaleOptions options)
    {
        using var measurement = ScaleMeasurement.Start();
        measurement.Items = 0;
        var process = Process.GetCurrentProcess();

        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        Thread.Sleep(300);

        var cpuAtStart = process.TotalProcessorTime;
        var wallAtStart = DateTimeOffset.UtcNow;
        Thread.Sleep(800);
        var cpuDelta = process.TotalProcessorTime - cpuAtStart;
        var wallDelta = DateTimeOffset.UtcNow - wallAtStart;

        var cpuPercent = wallDelta.TotalMilliseconds > 0
            ? cpuDelta.TotalMilliseconds / (wallDelta.TotalMilliseconds * Environment.ProcessorCount) * 100.0
            : 0;

        measurement.Passed = cpuPercent < 10.0;
        var result = measurement.Finish(ScaleScenarioNames.IdleCpu);
        return result with { CpuPercent = cpuPercent };
    }

    /// <summary>
    /// 打印结果表
    /// </summary>
    /// <param name="results">各场景结果</param>
    private static void Print(IEnumerable<ScaleResult> results)
    {
        Console.WriteLine();
        Console.WriteLine($"{"scenario",-22} {"items",12} {"elapsed",12} {"ops/sec",14} {"gen0",6} {"gen1",6} {"gen2",6} {"resident+KB",12} {"alloc/op",10} {"p50ms",9} {"p95ms",9} {"p99ms",9} {"p999ms",9} {"cpu%",7} {"result",6}");
        foreach (var result in results)
        {
            var allocPerOp = result.AllocatedBytes is long allocated && result.Items > 0 ? (allocated / (double)result.Items).ToString("F3", CultureInfo.InvariantCulture) : "-";
            var p50 = result.P50Ms is double v50 ? v50.ToString("F3", CultureInfo.InvariantCulture) : "-";
            var p95 = result.P95Ms is double v95 ? v95.ToString("F3", CultureInfo.InvariantCulture) : "-";
            var p99 = result.P99Ms is double v99 ? v99.ToString("F3", CultureInfo.InvariantCulture) : "-";
            var p999 = result.P999Ms is double v999 ? v999.ToString("F3", CultureInfo.InvariantCulture) : "-";
            var cpu = result.CpuPercent is double cpuValue ? cpuValue.ToString("F2", CultureInfo.InvariantCulture) : "-";
            Console.WriteLine($"{result.Name,-22} {result.Items,12:N0} {result.Elapsed.TotalSeconds,11:N3}s {result.OperationsPerSecond,14:N0} {result.Gen0,6:N0} {result.Gen1,6:N0} {result.Gen2,6:N0} {result.ResidentBytes / 1024,12:N0} {allocPerOp,10} {p50,9} {p95,9} {p99,9} {p999,9} {cpu,7} {(result.Passed ? "PASS" : "FAIL"),6}");
        }

        Console.WriteLine();
    }

    /// <summary>
    /// 规模场景里被订阅和发布的测试事件
    /// </summary>
    /// <remarks>
    /// 值只用来区分每次发布，事件本身不带业务含义。
    /// </remarks>
    /// <param name="Value">事件序号</param>
    private sealed record ScaleEvent(int Value);
}
