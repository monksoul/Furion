// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scope;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Loader;

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 故障注入下事件发布尾延迟的规模场景
/// </summary>
/// <remarks>
/// 故障注入指测试里主动让插件不停抛异常，看宿主和事件总线还能不能工作。
/// 无故障阶段并发发布事件取基线，异常风暴阶段让插件不停抛异常再跑同样时长。
/// 两个阶段都持续 FaultSeconds 秒、FaultWorkers 个线程并发。
/// 统计 P50 P95 P99 P999 延迟，尾延迟指最慢那一小撮发布的耗时。
/// P999 相当于一百次里最慢那一次的水平。
/// 异常风暴下 P999 必须不超过放行线，放行线取基线 P999 的 10 倍与 50 毫秒两者较大值。
/// 需要异常风暴插件的 dll 已复制到基准输出目录，缺文件直接报错。
/// </remarks>
internal static class FaultInjectionLatencyScale
{
    /// <summary>
    /// 运行故障注入长尾基准
    /// </summary>
    /// <param name="options">规模参数</param>
    /// <returns>测量结果</returns>
    public static async Task<ScaleResult> Run(ScaleOptions options)
    {
        using var measurement = ScaleMeasurement.Start();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var delivered = 0;
        for (var index = 0; index < 4; index++)
        {
            bus.Subscribe<FaultLatencyEvent>((_, _) =>
            {
                Interlocked.Increment(ref delivered);
                return Task.CompletedTask;
            }, "fault-bench");
        }

        var baseline = await RunPhaseAsync(bus, options, TimeSpan.FromSeconds(options.FaultSeconds));
        var fault = await RunWithStormAsync(bus, options, TimeSpan.FromSeconds(options.FaultSeconds));

        bus.RemoveAllAsync("fault-bench").GetAwaiter().GetResult();

        var baselineP999 = Percentile(baseline.Latencies, 0.999);
        var faultP999 = Percentile(fault.Latencies, 0.999);
        var guardBound = Math.Max(baselineP999 * 10.0, 50.0);
        var hostSurvived = fault.Ops > 0 && delivered > 0;
        var tailBounded = faultP999 <= guardBound;

        measurement.Items = baseline.Ops + fault.Ops;
        measurement.Passed = hostSurvived && tailBounded;

        Console.WriteLine($"  fault-tail baseline ops={baseline.Ops:N0} p50={Percentile(baseline.Latencies, 0.50).ToString("F3", CultureInfo.InvariantCulture)}" +
            $" p95={Percentile(baseline.Latencies, 0.95).ToString("F3", CultureInfo.InvariantCulture)} p99={Percentile(baseline.Latencies, 0.99).ToString("F3", CultureInfo.InvariantCulture)}" +
            $" p999={baselineP999.ToString("F3", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"  fault-tail storm    ops={fault.Ops:N0} p50={Percentile(fault.Latencies, 0.50).ToString("F3", CultureInfo.InvariantCulture)}" +
            $" p95={Percentile(fault.Latencies, 0.95).ToString("F3", CultureInfo.InvariantCulture)} p99={Percentile(fault.Latencies, 0.99).ToString("F3", CultureInfo.InvariantCulture)}" +
            $" p999={faultP999.ToString("F3", CultureInfo.InvariantCulture)} guardBound={guardBound.ToString("F1", CultureInfo.InvariantCulture)}");

        var result = measurement.Finish(ScaleScenarioNames.FaultInjectionLatency);
        return result with
        {
            P50Ms = Percentile(fault.Latencies, 0.50),
            P95Ms = Percentile(fault.Latencies, 0.95),
            P99Ms = Percentile(fault.Latencies, 0.99),
            P999Ms = faultP999
        };
    }

    /// <summary>
    /// 在无故障下并发运行一个测量阶段
    /// </summary>
    /// <param name="bus">事件总线</param>
    /// <param name="options">规模参数</param>
    /// <param name="duration">阶段持续时长</param>
    /// <returns>操作数与延迟样本</returns>
    private static Task<PhaseResult> RunPhaseAsync(FurionEventBus bus, ScaleOptions options, TimeSpan duration) =>
        RunConcurrentAsync(bus, options.FaultWorkers, duration);

    /// <summary>
    /// 激活异常风暴插件后并发运行一个测量阶段
    /// </summary>
    /// <param name="bus">事件总线</param>
    /// <param name="options">规模参数</param>
    /// <param name="duration">阶段持续时长</param>
    /// <returns>操作数与延迟样本</returns>
    /// <exception cref="FileNotFoundException">异常风暴插件程序集不在基准输出目录时抛出</exception>
    /// <exception cref="InvalidOperationException">异常风暴插件类型不存在时抛出</exception>
    private static async Task<PhaseResult> RunWithStormAsync(FurionEventBus bus, ScaleOptions options, TimeSpan duration)
    {
        var dllPath = Path.Combine(AppContext.BaseDirectory, "Furion.Tests.FaultInjection.ExceptionStorm.dll");
        if (!File.Exists(dllPath))
        {
            throw new FileNotFoundException("Fault injection plugin assembly was not copied to the benchmark output.", dllPath);
        }

        var alc = new AssemblyLoadContext("furion-bench-fault", isCollectible: true);
        try
        {
            var assembly = alc.LoadFromAssemblyPath(dllPath);
            var type = assembly.GetType("Furion.Tests.FaultInjection.ExceptionStorm.ExceptionStormPlugin")
                ?? throw new InvalidOperationException("Exception storm plugin type was not found.");
            var plugin = (IFurionPlugin)Activator.CreateInstance(type)!;
            var context = new BenchmarkPluginContext(bus);
            await plugin.StartAsync(context, CancellationToken.None);

            await Task.Delay(100);
            var result = await RunConcurrentAsync(bus, options.FaultWorkers, duration);

            await plugin.StopAsync(context, CancellationToken.None);
            return result;
        }
        finally
        {
            alc.Unload();
        }
    }

    /// <summary>
    /// 起多个工作线程并发发布事件并收集延迟
    /// </summary>
    /// <param name="bus">事件总线</param>
    /// <param name="workers">工作线程数</param>
    /// <param name="duration">运行时长</param>
    /// <returns>操作数与延迟样本</returns>
    private static async Task<PhaseResult> RunConcurrentAsync(FurionEventBus bus, int workers, TimeSpan duration)
    {
        using var cts = new CancellationTokenSource(duration);
        var latencies = new ConcurrentQueue<double>();
        long ops = 0;

        var tasks = new Task[workers];
        for (var worker = 0; worker < workers; worker++)
        {
            tasks[worker] = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    var start = Stopwatch.GetTimestamp();
                    await bus.PublishAsync(new FaultLatencyEvent(1), CancellationToken.None);
                    var end = Stopwatch.GetTimestamp();
                    latencies.Enqueue((end - start) * 1000.0 / Stopwatch.Frequency);
                    Interlocked.Increment(ref ops);
                }
            });
        }

        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(duration.TotalSeconds + 10));
        var samples = latencies.ToArray();
        Array.Sort(samples);
        return new PhaseResult(ops, samples);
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
    /// 一个测量阶段的结果
    /// </summary>
    /// <remarks>
    /// 延迟样本在产出前已按升序排好，分位值可直接按下标取。
    /// 只读记录，创建后不能再改。
    /// </remarks>
    /// <param name="Ops">完成操作数</param>
    /// <param name="Latencies">已排序延迟毫秒样本</param>
    private readonly record struct PhaseResult(long Ops, double[] Latencies);

    /// <summary>
    /// 故障注入场景里被并发发布的测试事件
    /// </summary>
    /// <remarks>
    /// 所有线程发布的是同一个事件类型的不同实例。
    /// Value 只让每次发布的对象不同，不参与测时。
    /// </remarks>
    /// <param name="Value">事件序号</param>
    private sealed record FaultLatencyEvent(int Value);

    /// <summary>
    /// 启动异常风暴插件用的最小插件上下文假实现
    /// </summary>
    /// <remarks>
    /// 替掉真实运行时传给插件 StartAsync 的上下文，插件标识与清单都写死成 bench-fault。
    /// 服务提供器是一个空的 DI 容器，日志直接丢弃，事件总线用被测的真实总线。
    /// </remarks>
    /// <param name="eventBus">被测的事件总线</param>
    private sealed class BenchmarkPluginContext(FurionEventBus eventBus) : IFurionPluginContext
    {
        /// <inheritdoc />
        public string PluginId => "bench-fault";

        /// <inheritdoc />
        public FurionPluginManifest Manifest { get; } = new()
        {
            Id = "bench-fault",
            Name = "bench-fault",
            Version = "1.0.0"
        };

        /// <inheritdoc />
        public IFurionPluginEnvironment Environment => new FurionPluginEnvironment("bench-fault", AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "data"), new ConfigurationBuilder().Build());

        /// <inheritdoc />
        public IServiceProvider Services { get; } = new ServiceCollection().BuildServiceProvider();

        /// <inheritdoc />
        public ILogger Logger { get; } = NullLogger.Instance;

        /// <inheritdoc />
        public IFurionEventBus EventBus => eventBus;

        /// <inheritdoc />
        public IFurionPluginResourceLedger Resources => throw new NotSupportedException("The benchmark context does not provide a resource ledger.");
    }
}
