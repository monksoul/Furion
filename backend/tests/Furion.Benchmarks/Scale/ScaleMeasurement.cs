// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics;

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 测量一段场景的一段场景外面的秒表，计算耗时、GC 次数和内存增量
/// </summary>
/// <remarks>
/// 秒表指测量耗时的计时器，GC 指 .NET 回收不再使用内存的动作。
/// 开始时记下秒表起点与各代 GC 次数，结束时扣出差值产出 ScaleResult。
/// 结束后托管内存比开始时多出的部分超过 64 MB，就判这个场景有残留泄漏。
/// 残留指场景结束后本应释放却还占着的内存或引用。
/// 必须调用 Finish 才会产出结果，漏调只是停表。
/// </remarks>
internal sealed class ScaleMeasurement : IDisposable
{
    /// <summary>
    /// 计时器
    /// </summary>
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    /// <summary>
    /// 开始时各代 GC 次数
    /// </summary>
    /// <remarks>
    /// 在基线全量回收之后采样，场景统计不把测量自身的强制回收算进去。
    /// </remarks>
    private readonly int[] _gcCounts;

    /// <summary>
    /// 开始时托管驻留字节
    /// </summary>
    private readonly long _residentBytes;

    /// <summary>
    /// 初始化测量器并先建立干净基线
    /// </summary>
    public ScaleMeasurement()
    {
        _residentBytes = GC.GetTotalMemory(forceFullCollection: true);
        _gcCounts = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
    }

    /// <summary>
    /// 是否已经收尾
    /// </summary>
    private bool _finished;

    /// <summary>
    /// 处理的条目数
    /// </summary>
    public long Items { get; set; }

    /// <summary>
    /// 通过条件是否成立
    /// </summary>
    public bool Passed { get; set; }

    /// <summary>
    /// 总分配字节，仅同步场景采集
    /// </summary>
    public long AllocatedBytes { get; set; }

    /// <summary>
    /// 驻留增量上限，超过即判为残留泄漏，默认 64 MB
    /// </summary>
    public long ResidentCeilingBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>
    /// 开始一次测量
    /// </summary>
    /// <returns>测量器</returns>
    public static ScaleMeasurement Start() => new();

    /// <summary>
    /// 收尾并产出结果
    /// </summary>
    /// <param name="name">场景名</param>
    /// <returns>测量结果</returns>
    public ScaleResult Finish(string name)
    {
        _finished = true;
        _stopwatch.Stop();
        var gen0 = GC.CollectionCount(0) - _gcCounts[0];
        var gen1 = GC.CollectionCount(1) - _gcCounts[1];
        var gen2 = GC.CollectionCount(2) - _gcCounts[2];
        var residentAfter = GC.GetTotalMemory(forceFullCollection: true);
        var residentGrowth = Math.Max(0, residentAfter - _residentBytes);
        var operationsPerSecond = Items > 0 ? Items / _stopwatch.Elapsed.TotalSeconds : 0;
        var residentClean = residentGrowth <= ResidentCeilingBytes;

        if (!residentClean)
        {
            Console.Error.WriteLine($"DIAG resident growth {residentGrowth / 1024 / 1024}MB exceeded ceiling {ResidentCeilingBytes / 1024 / 1024}MB for {name}");
        }

        return new ScaleResult(
            name,
            Items,
            _stopwatch.Elapsed,
            operationsPerSecond,
            gen0,
            gen1,
            gen2,
            residentGrowth,
            AllocatedBytes > 0 ? AllocatedBytes : null,
            Passed && residentClean);
    }

    /// <summary>
    /// 未调用 Finish 时只停表
    /// </summary>
    public void Dispose()
    {
        if (!_finished)
        {
            _stopwatch.Stop();
        }
    }
}
