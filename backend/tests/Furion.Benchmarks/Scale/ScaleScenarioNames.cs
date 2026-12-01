// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 规模场景名
/// </summary>
/// <remarks>
/// 场景的失败占位结果与通过结果必须同名，基线比对才认得出是同一个场景。
/// 名字与 <c>scale-baseline.json</c> 的键一一对应，每个名字只在这里写一次。
/// </remarks>
internal static class ScaleScenarioNames
{
    /// <summary>
    /// 事件总线广播与定向发布
    /// </summary>
    public const string EventBus = "event-bus";

    /// <summary>
    /// 在途请求登记
    /// </summary>
    public const string RequestTracker = "request-tracker";

    /// <summary>
    /// 并发发布延迟
    /// </summary>
    public const string ConcurrencyLatency = "event-concurrency-latency";

    /// <summary>
    /// 空闲 CPU
    /// </summary>
    public const string IdleCpu = "idle-cpu";

    /// <summary>
    /// 装载上下文回收
    /// </summary>
    public const string AlcRecycling = "alc-recycling";

    /// <summary>
    /// 故障注入尾部延迟
    /// </summary>
    public const string FaultInjectionLatency = "fault-injection-tail";
}
