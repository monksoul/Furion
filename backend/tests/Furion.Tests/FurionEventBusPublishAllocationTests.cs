// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 事件发布热路径分配的测试
/// </summary>
/// <remarks>
/// 观测采集的采样率必须实际减少发布线程上的分配。
/// 测量在调用线程上同步完成。
/// </remarks>
public sealed class FurionEventBusPublishAllocationTests
{
    /// <summary>
    /// 验证调低采样率降低信息级事件发布分配
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_InformationEvents_SamplingLowersAllocation(CancellationToken cancellationToken)
    {
        var none = Measure(null, cancellationToken);
        var full = Measure(1.0, cancellationToken);
        var sampled = Measure(0.01, cancellationToken);

        await Assert.That(full).IsGreaterThan(none)
            .Because($"capture must cost allocations; none={none}, full={full}");
        await Assert.That(sampled).IsLessThan(full * 95 / 100)
            .Because($"sampling must cut publish-path allocations; full={full}, sampled={sampled}");
    }

    /// <summary>
    /// 按采样率测量一轮发布的总分配
    /// </summary>
    /// <param name="sampleRate">观测采集采样率，空表示不挂事件缓冲</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次测量发布线程分配字节数</returns>
    private static long Measure(double? sampleRate, CancellationToken cancellationToken)
    {
        var options = new FurionEventOptions();
        if (sampleRate is { } rate)
        {
            options.CaptureSampleRate = rate;
        }

        var buffer = sampleRate is null ? null : new FurionEventBuffer();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, options: options, eventBuffer: buffer);
        using var subscription = bus.Subscribe<Dictionary<string, string>>(static (_, _) => Task.CompletedTask);
        for (var index = 0; index < 32; index++)
        {
            bus.PublishAsync(new Dictionary<string, string> { ["k"] = "v" }, cancellationToken).GetAwaiter().GetResult(); // furion-wait-discipline-ignore: allocation sampling must stay synchronous on the calling thread | 为何有界: 只做本线程 GC 分配采样，无外部等待
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 256; index++)
        {
            bus.PublishAsync(new Dictionary<string, string> { ["k"] = "v" }, cancellationToken).GetAwaiter().GetResult(); // furion-wait-discipline-ignore: allocation sampling must stay synchronous on the calling thread | 为何有界: 只做本线程 GC 分配采样，无外部等待
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        bus.RemoveAllAsync("sampling-probe").GetAwaiter().GetResult(); // furion-wait-discipline-ignore: allocation sampling must stay synchronous on the calling thread | 为何有界: 只做本线程 GC 分配采样，无外部等待
        return allocated;
    }
}
