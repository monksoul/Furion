// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Events;

/// <summary>
/// 事件总线发布基准，测一次事件发布要多久、分配多少内存
/// </summary>
/// <remarks>
/// 事件总线指插件之间发布与订阅消息的通道，发布一次所有订阅者都会收到。
/// 订阅者数量由基准参数 SubscriberCount 决定，取值 1、16 或 256。
/// 订阅者收到事件后立刻返回，测到的开销集中在发布与派发。
/// WithBuffer 为真时挂上生产装配的事件缓冲，发布路径包含每发一次的负载 JSON 序列化。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class EventBusPublishBenchmarks
{
    /// <summary>
    /// 被测事件总线
    /// </summary>
    private FurionEventBus _bus = default!;

    /// <summary>
    /// 订阅者数量，取值 1、16 或 256
    /// </summary>
    [Params(1, 16, 256)]
    public int SubscriberCount { get; set; }

    /// <summary>
    /// 是否挂上生产装配的事件缓冲，真时复现含负载序列化的发布路径
    /// </summary>
    [Params(false, true)]
    public bool WithBuffer { get; set; }

    /// <summary>
    /// 基准开始前按数量建立订阅者
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        FurionEventBuffer? buffer = WithBuffer ? new FurionEventBuffer(10000) : null;
        _bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, eventBuffer: buffer);
        for (var index = 0; index < SubscriberCount; index++)
        {
            _bus.Subscribe<PingEvent>(static (_, _) => Task.CompletedTask, "bench-plugin");
        }
    }

    /// <summary>
    /// 发布一次事件并等待全部订阅者处理完成
    /// </summary>
    /// <returns>发布完成的任务</returns>
    [Benchmark(Baseline = true)]
    public Task PublishAsync() => _bus.PublishAsync(new PingEvent(1), CancellationToken.None);

    /// <summary>
    /// 基准结束后移除这个插件的全部订阅
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _bus.RemoveAllAsync("bench-plugin").GetAwaiter().GetResult();

    /// <summary>
    /// 发布性能基准里使用的测试事件
    /// </summary>
    /// <remarks>
    /// 事件总线发布一次后，所有订阅者都会收到同一个事件实例。
    /// Value 只让事件对象带上一点数据，不参与测时。
    /// </remarks>
    /// <param name="Value">事件序号</param>
    private sealed record PingEvent(int Value);
}
