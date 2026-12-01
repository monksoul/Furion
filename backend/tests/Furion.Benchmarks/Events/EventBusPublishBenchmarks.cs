// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Events;

/// <summary>
/// 事件总线单次发布基准
/// </summary>
/// <remarks>
/// 事件总线指插件之间发布与订阅消息的通道，发布一次所有订阅者都会收到。
/// 开启事件缓冲时，发布路径包含负载序列化。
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
    /// 是否挂事件缓冲，真时含负载序列化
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
    [Benchmark(Baseline = true)]
    public Task PublishAsync() => _bus.PublishAsync(new PingEvent(1), CancellationToken.None);

    /// <summary>
    /// 基准结束后移除这个插件的全部订阅
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _bus.RemoveAllAsync("bench-plugin").GetAwaiter().GetResult();

    /// <summary>
    /// 发布基准用测试事件
    /// </summary>
    /// <param name="Value">事件序号</param>
    private sealed record PingEvent(int Value);
}
