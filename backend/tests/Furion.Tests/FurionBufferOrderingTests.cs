// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Tests;

/// <summary>
/// 事件与日志缓冲同时间戳排序的测试
/// </summary>
/// <remarks>
/// 同一时刻的多条记录按追加序列稳定排序，最新追加的排在最前。
/// 重复查询返回同一顺序。
/// </remarks>
public sealed class FurionBufferOrderingTests
{
    /// <summary>
    /// 验证事件缓冲同一时刻按追加序列返回
    /// </summary>
    [Test]
    public async Task EventBuffer_SameTimestamp_ReturnsStableNewestFirstOrder()
    {
        var timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var buffer = new FurionEventBuffer();
        for (var index = 0; index < 32; index++)
        {
            buffer.Append(new FurionEventRecord(Guid.NewGuid(), timestamp, "p", "TestEvent", LogLevel.Information,
                "event-" + index, null));
        }

        var first = buffer.Query(null, null, null, 1, 32);
        var second = buffer.Query(null, null, null, 1, 32);

        await Assert.That(first.Items.Count).IsEqualTo(32);
        for (var index = 0; index < 32; index++)
        {
            await Assert.That(first.Items[index].Message).IsEqualTo("event-" + (31 - index));
            await Assert.That(second.Items[index].Message).IsEqualTo("event-" + (31 - index));
        }
    }

    /// <summary>
    /// 验证日志缓冲同一时刻按追加序列返回
    /// </summary>
    [Test]
    public async Task LogBuffer_SameTimestamp_ReturnsStableNewestFirstOrder()
    {
        var timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var buffer = new FurionLogBuffer();
        for (var index = 0; index < 32; index++)
        {
            buffer.Append(new FurionLogRecord(Guid.NewGuid(), timestamp, LogLevel.Information, "log-" + index,
                "test", null));
        }

        var first = buffer.Query(null, null, null, 1, 32);
        var second = buffer.Query(null, null, null, 1, 32);

        await Assert.That(first.Items.Count).IsEqualTo(32);
        for (var index = 0; index < 32; index++)
        {
            await Assert.That(first.Items[index].Message).IsEqualTo("log-" + (31 - index));
            await Assert.That(second.Items[index].Message).IsEqualTo("log-" + (31 - index));
        }
    }
}
