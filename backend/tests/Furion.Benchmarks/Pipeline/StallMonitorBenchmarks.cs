// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Watchdog;

namespace Furion.Benchmarks.Pipeline;

/// <summary>
/// 同步段停滞判定基准
/// </summary>
/// <remarks>
/// 判定耗时与分配不应随同插件在飞同步段数量增长。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class StallMonitorBenchmarks
{
    /// <summary>
    /// 同插件在飞同步段数量，取值 1、64 或 1024
    /// </summary>
    [Params(1, 64, 1024)]
    public int ConcurrentEntries { get; set; }

    /// <summary>
    /// 基准用插件标识
    /// </summary>
    private string _pluginId = default!;

    /// <summary>
    /// 在飞同步段的登记令牌
    /// </summary>
    private long[] _tokens = [];

    /// <summary>
    /// 判定用时钟
    /// </summary>
    private static readonly TimeProvider s_clock = TimeProvider.System;

    /// <summary>
    /// 基准开始前登记指定数量的在飞同步段
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _pluginId = "bench-stall-" + Guid.NewGuid().ToString("N");
        _tokens = new long[ConcurrentEntries];
        var now = s_clock.GetUtcNow();
        for (var index = 0; index < _tokens.Length; index++)
        {
            _tokens[index] = FurionInvocationStallMonitor.Enter(_pluginId, now);
        }
    }

    /// <summary>
    /// 判定一次同步段是否停滞
    /// </summary>
    /// <returns>停滞超限时返回真</returns>
    [Benchmark]
    public bool TryGetStall() => FurionInvocationStallMonitor.TryGetStall(_pluginId, TimeSpan.MaxValue, s_clock, out _);

    /// <summary>
    /// 基准结束后取消登记
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var token in _tokens)
        {
            FurionInvocationStallMonitor.Leave(_pluginId, token);
        }

        FurionInvocationStallMonitor.Clear(_pluginId);
    }
}
