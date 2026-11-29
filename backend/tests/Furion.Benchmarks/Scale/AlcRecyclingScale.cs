// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime;
using System.Runtime.Loader;

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 验证插件程序集卸载后能否被 .NET 内存回收的规模场景
/// </summary>
/// <remarks>
/// ALC 即可回收程序集加载上下文，是 .NET 装载插件 dll 的独立容器。
/// 一个插件一个容器，卸载插件时整容器一起释放内存。
/// GC 指 .NET 回收不再使用内存的动作，弱引用指不阻止对象被回收的引用。
/// 对象被回收后弱引用就读不到目标，据此判断容器释放成功。
/// 每次装载真实的 TestPlugin.dll，调用其方法后卸载，再用弱引用等 GC 回收。
/// 重复 AlcRounds 次，任一次超过 5 秒还没回收就判失败，结果取平均值。
/// 需要 TestPlugin.dll 已复制到基准输出目录，缺文件直接报错。
/// </remarks>
internal static class AlcRecyclingScale
{
    /// <summary>
    /// 单次回收确认的最长等待时间，固定 5 秒
    /// </summary>
    private static readonly TimeSpan s_recycleTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 运行 ALC 回收基准
    /// </summary>
    /// <param name="options">规模参数</param>
    /// <returns>测量结果</returns>
    public static ScaleResult Run(ScaleOptions options)
    {
        var dllPath = LocateFixture("Furion.TestPlugin.dll");
        using var measurement = ScaleMeasurement.Start();
        var rounds = new List<RoundResult>(options.AlcRounds);

        for (var round = 0; round < options.AlcRounds; round++)
        {
            rounds.Add(RunRound(dllPath));
        }

        var success = rounds.Count(static result => result.Success);
        var avgRecycleMs = rounds.Average(static result => result.RecycleTimeMs);
        var avgBeforeKb = (long)rounds.Average(static result => result.ManagedBeforeKb);
        var avgAfterUnloadKb = (long)rounds.Average(static result => result.ManagedAfterUnloadKb);
        var avgAfterRecycleKb = (long)rounds.Average(static result => result.ManagedAfterRecycleKb);

        measurement.Items = options.AlcRounds;
        measurement.Passed = success == options.AlcRounds;
        var result = measurement.Finish(ScaleScenarioNames.AlcRecycling);

        Console.WriteLine($"  alc-recycling rounds={options.AlcRounds} reclaimed={success} avgRecycleMs={avgRecycleMs.ToString("F1", CultureInfo.InvariantCulture)}" +
            $" beforeKB={avgBeforeKb:N0} loadedKB={avgAfterUnloadKb:N0} afterRecycleKB={avgAfterRecycleKb:N0} deltaKB={(avgAfterRecycleKb - avgBeforeKb):N0}");

        return result with
        {
            AlcRecycleSuccess = (double)success / options.AlcRounds,
            AlcRecycleTimeMs = avgRecycleMs,
            MemoryBeforeKb = avgBeforeKb,
            MemoryAfterUnloadKb = avgAfterUnloadKb,
            MemoryAfterRecycleKb = avgAfterRecycleKb
        };
    }

    /// <summary>
    /// 执行一次装载、激活、卸载与回收确认
    /// </summary>
    /// <param name="dllPath">插件程序集完整路径</param>
    /// <returns>单轮测量</returns>
    private static RoundResult RunRound(string dllPath)
    {
        ForceFullCollect();
        var managedBefore = GC.GetTotalMemory(forceFullCollection: true);

        var (weak, managedLoaded) = LoadAndActivate(dllPath);

        var (reclaimed, recycleMs, gen2) = WaitForRecycle(weak);
        var managedAfterRecycle = GC.GetTotalMemory(forceFullCollection: true);

        return new RoundResult
        {
            Success = reclaimed,
            RecycleTimeMs = recycleMs,
            Gen2Collections = gen2,
            ManagedBeforeKb = managedBefore / 1024,
            ManagedAfterUnloadKb = managedLoaded / 1024,
            ManagedAfterRecycleKb = managedAfterRecycle / 1024
        };
    }

    /// <summary>
    /// 装载并激活插件，返回弱引用与装载时驻留内存
    /// </summary>
    /// <param name="dllPath">插件程序集完整路径</param>
    /// <returns>指向装载上下文的弱引用与装载中托管字节读数</returns>
    /// <exception cref="InvalidOperationException">测试插件入口类型或 Add 方法不存在时抛出</exception>
    private static (WeakReference Weak, long ManagedLoaded) LoadAndActivate(string dllPath)
    {
        var alc = new AssemblyLoadContext("furion-bench-" + Guid.NewGuid().ToString("N"), isCollectible: true);
        try
        {
            var assembly = alc.LoadFromAssemblyPath(dllPath);
            var type = assembly.GetType("Furion.TestPlugin.FurionTestPlugin")
                ?? throw new InvalidOperationException("Test plugin entry type was not found.");

            var add = type.GetMethod("Add", BindingFlags.Public | BindingFlags.Static)
                ?? throw new InvalidOperationException("Test plugin Add method was not found.");
            var sum = (int)add.Invoke(null, [1, 2])!;
            GC.KeepAlive(sum);

            var instance = Activator.CreateInstance(type);
            GC.KeepAlive(instance);

            var managedLoaded = GC.GetTotalMemory(forceFullCollection: false);
            return (new WeakReference(alc), managedLoaded);
        }
        finally
        {
            alc.Unload();
        }
    }

    /// <summary>
    /// 限时轮询弱引用，确认装载上下文已回收
    /// </summary>
    /// <param name="weak">指向装载上下文的弱引用</param>
    /// <returns>是否回收、回收耗时毫秒、第二代回收次数</returns>
    private static (bool Success, double RecycleTimeMs, long Gen2Collections) WaitForRecycle(WeakReference weak)
    {
        var stopwatch = Stopwatch.StartNew();
        var gen2Before = GC.CollectionCount(2);

        while (weak.IsAlive)
        {
            if (stopwatch.Elapsed > s_recycleTimeout)
            {
                return (false, stopwatch.Elapsed.TotalMilliseconds, GC.CollectionCount(2) - gen2Before);
            }

            ForceFullCollect();
            Thread.Sleep(5);
        }

        return (true, stopwatch.Elapsed.TotalMilliseconds, GC.CollectionCount(2) - gen2Before);
    }

    /// <summary>
    /// 执行一次压缩大对象堆的完整阻塞回收
    /// </summary>
    private static void ForceFullCollect()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
    }

    /// <summary>
    /// 在基准输出目录定位夹具程序集
    /// </summary>
    /// <param name="fileName">程序集文件名</param>
    /// <returns>完整路径</returns>
    /// <exception cref="FileNotFoundException">夹具程序集未复制到输出目录时抛出</exception>
    private static string LocateFixture(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Fixture assembly was not copied to the benchmark output: {fileName}.", path);
        }

        return path;
    }

    /// <summary>
    /// 一次回收测量的结果
    /// </summary>
    /// <remarks>
    /// 只读结构，创建后不能再改字段。
    /// 内存列以千字节为单位，时间是毫秒。
    /// </remarks>
    private readonly struct RoundResult
    {
        /// <summary>
        /// 装载上下文是否被回收
        /// </summary>
        public bool Success { get; init; }

        /// <summary>
        /// 回收耗时毫秒
        /// </summary>
        public double RecycleTimeMs { get; init; }

        /// <summary>
        /// 第二代回收次数
        /// </summary>
        public long Gen2Collections { get; init; }

        /// <summary>
        /// 装载前托管内存千字节
        /// </summary>
        public long ManagedBeforeKb { get; init; }

        /// <summary>
        /// 装载中托管内存千字节
        /// </summary>
        public long ManagedAfterUnloadKb { get; init; }

        /// <summary>
        /// 完整回收后托管内存千字节
        /// </summary>
        public long ManagedAfterRecycleKb { get; init; }
    }
}
