// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 看门狗观测通道计数测试
/// </summary>
/// <remarks>
/// 通道满时丢弃事件，计数必须可被诊断读取。
/// </remarks>
public sealed class FurionWatchdogObservationChannelTests
{
    /// <summary>
    /// 验证通道满时丢弃计数递增
    /// </summary>
    [Test]
    public async Task DroppedCountIsObservable()
    {
        var before = FurionWatchdogObservationChannel.Snapshot();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            FurionWatchdogObservationChannel.Enqueue(() => gate.Task);
            for (var index = 0; index < FurionWatchdogObservationChannel.Capacity + 64; index++)
            {
                FurionWatchdogObservationChannel.Enqueue(static () => Task.CompletedTask);
            }

            var during = FurionWatchdogObservationChannel.Snapshot();

            await Assert.That(during.Dropped).IsGreaterThan(before.Dropped)
                .Because("a full observation channel must expose the dropped event count for diagnostics.");
        }
        finally
        {
            gate.TrySetResult(true);
        }
    }
}
