// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 单个规模场景跑完后产出的一行测量数据
/// </summary>
/// <remarks>
/// 只采本场景需要的列，用不到的列留空，比如纯同步场景没有并发延迟列。
/// 并发延迟列只对并发场景有效，ALC 与内存列只对回收场景有效。
/// 场景未通过时整个规模运行退出码记为失败。
/// </remarks>
/// <param name="Name">场景名</param>
/// <param name="Items">处理的条目数</param>
/// <param name="Elapsed">总耗时</param>
/// <param name="OperationsPerSecond">每秒处理条目数</param>
/// <param name="Gen0">0 代 GC 次数</param>
/// <param name="Gen1">1 代 GC 次数</param>
/// <param name="Gen2">2 代 GC 次数</param>
/// <param name="ResidentBytes">结束后仍驻留的托管字节增量</param>
/// <param name="AllocatedBytes">总分配字节，仅同步场景采集</param>
/// <param name="Passed">场景是否通过</param>
/// <param name="P50Ms">并发延迟中位毫秒，仅并发场景采集，默认空</param>
/// <param name="P95Ms">并发延迟 95 分位毫秒，仅并发场景采集，默认空</param>
/// <param name="P99Ms">并发延迟 99 分位毫秒，仅并发场景采集，默认空</param>
/// <param name="P999Ms">并发延迟 99.9 分位毫秒，仅并发场景采集，默认空</param>
/// <param name="CpuPercent">空闲窗口进程 CPU 占比百分比，仅空闲场景采集，默认空</param>
/// <param name="AlcRecycleSuccess">装载上下文回收成功比例零到一，仅 ALC 回收场景采集，默认空</param>
/// <param name="AlcRecycleTimeMs">单轮回收平均耗时毫秒，仅 ALC 回收场景采集，默认空</param>
/// <param name="MemoryBeforeKb">装载前托管内存千字节平均，仅 ALC 回收场景采集，默认空</param>
/// <param name="MemoryAfterUnloadKb">装载中托管内存千字节平均，仅 ALC 回收场景采集，默认空</param>
/// <param name="MemoryAfterRecycleKb">完整回收后托管内存千字节平均，仅 ALC 回收场景采集，默认空</param>
internal sealed record ScaleResult(
    string Name,
    long Items,
    TimeSpan Elapsed,
    double OperationsPerSecond,
    long Gen0,
    long Gen1,
    long Gen2,
    long ResidentBytes,
    long? AllocatedBytes,
    bool Passed,
    double? P50Ms = null,
    double? P95Ms = null,
    double? P99Ms = null,
    double? P999Ms = null,
    double? CpuPercent = null,
    double? AlcRecycleSuccess = null,
    double? AlcRecycleTimeMs = null,
    long? MemoryBeforeKb = null,
    long? MemoryAfterUnloadKb = null,
    long? MemoryAfterRecycleKb = null);
