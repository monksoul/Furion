// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Events;

/// <summary>
/// 事件总线批量订阅登记基准
/// </summary>
/// <remarks>
/// 登记耗时应随订阅数线性增长，不随订阅数平方增长。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class EventBusRegistrationBenchmarks
{
    /// <summary>
    /// 被测事件总线
    /// </summary>
    private FurionEventBus _bus = default!;

    /// <summary>
    /// 单次基准登记的订阅数，取 1k、10k 或 100k
    /// </summary>
    [Params(1000, 10000, 100000)]
    public int SubscriberCount { get; set; }

    /// <summary>
    /// 批量登记的取消订阅句柄
    /// </summary>
    private IDisposable[] _handles = [];

    /// <summary>
    /// 基准开始前创建空事件总线
    /// </summary>
    [GlobalSetup]
    public void Setup() => _bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);

    /// <summary>
    /// 释放订阅句柄并清空事件登记
    /// </summary>
    [IterationSetup]
    public void ResetSubscriptions()
    {
        DisposeHandles();
        _bus.RemoveAllAsync("bench-registration").GetAwaiter().GetResult();
    }

    /// <summary>
    /// 登记指定数量的订阅
    /// </summary>
    /// <returns>登记后的订阅数</returns>
    [Benchmark]
    public int Subscribe()
    {
        _handles = new IDisposable[SubscriberCount];
        for (var index = 0; index < SubscriberCount; index++)
        {
            _handles[index] = _bus.Subscribe<RegistrationEvent>(static (_, _) => Task.CompletedTask, "bench-registration");
        }

        return _bus.SubscriptionCount(typeof(RegistrationEvent));
    }

    /// <summary>
    /// 基准结束后取消全部订阅
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        DisposeHandles();
        _bus.RemoveAllAsync("bench-registration").GetAwaiter().GetResult();
    }

    /// <summary>
    /// 释放句柄并清空列表
    /// </summary>
    private void DisposeHandles()
    {
        foreach (var handle in _handles)
        {
            handle.Dispose();
        }

        _handles = [];
    }

    /// <summary>
    /// 订阅基准用测试事件
    /// </summary>
    /// <param name="Value">事件序号</param>
    private sealed record RegistrationEvent(int Value);
}
