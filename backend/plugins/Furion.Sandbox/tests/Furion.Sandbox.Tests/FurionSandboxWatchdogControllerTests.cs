// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnostics;
using Furion.Events;
using Furion.Events.Records;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Watchdog;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 看门狗明细端点测试
/// </summary>
public sealed class FurionSandboxWatchdogControllerTests
{
    /// <summary>
    /// 验证看门狗明细按插件过滤并映射字段
    /// </summary>
    [Test]
    public async Task WatchdogDetail_ReturnsFilteredRows()
    {
        var timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var store = new StubWatchdogStore
        {
            Timeouts =
            [
                new FurionWatchdogTimeoutRecord("alpha", "activate", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), FurionWatchdogDisposition.Abandoned, true, timestamp),
                new FurionWatchdogTimeoutRecord("beta", "activate", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), FurionWatchdogDisposition.Canceled, false, timestamp)
            ],
            Guards =
            [
                new FurionWatchdogGuardRecord("alpha", "request", "endpoint", timestamp, timestamp.AddSeconds(30))
            ]
        };
        var controller = new ObservabilityController(null!, null!, null!, store, null!, null!);

        var result = controller.WatchdogDetail("alpha", 10);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxWatchdogDetailRow>())!;
        var timeout = (await Assert.That(body.Timeouts).HasSingleItem())!;
        await Assert.That(timeout.PluginId).IsEqualTo("alpha");
        await Assert.That(timeout.Phase).IsEqualTo("activate");
        await Assert.That(timeout.TimeoutMs).IsEqualTo(2000);
        await Assert.That(timeout.ElapsedMs).IsEqualTo(3000);
        await Assert.That(timeout.Disposition).IsEqualTo("abandoned");
        await Assert.That(timeout.ResourcesReleased).IsTrue();
        await Assert.That(timeout.TimestampUtc).IsEqualTo(timestamp);

        var guard = (await Assert.That(body.Guards).HasSingleItem())!;
        await Assert.That(guard.PluginId).IsEqualTo("alpha");
        await Assert.That(guard.Scope).IsEqualTo("endpoint");
        await Assert.That(guard.DeadlineUtc).IsEqualTo(timestamp.AddSeconds(30));
    }

    /// <summary>
    /// 验证守卫明细按开始时间保留最新的记录
    /// </summary>
    [Test]
    public async Task WatchdogDetail_Limit_KeepsNewestGuards()
    {
        var timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var store = new StubWatchdogStore
        {
            Guards =
            [
                new FurionWatchdogGuardRecord("alpha", "request", "first", timestamp, timestamp.AddSeconds(30)),
                new FurionWatchdogGuardRecord("alpha", "request", "second", timestamp.AddSeconds(1), timestamp.AddSeconds(31)),
                new FurionWatchdogGuardRecord("alpha", "request", "third", timestamp.AddSeconds(2), timestamp.AddSeconds(32))
            ]
        };
        var controller = new ObservabilityController(null!, null!, null!, store, null!, null!);

        var result = controller.WatchdogDetail("alpha", 2);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxWatchdogDetailRow>())!;
        await Assert.That(body.Guards.Select(static guard => guard.Scope)).IsEquivalentTo(["third", "second"]);
    }

    /// <summary>
    /// 验证指标返回保留的超时记录总数
    /// </summary>
    [Test]
    public async Task Metrics_ReportsRetainedTimeoutCount()
    {
        var timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var timeouts = Enumerable.Range(0, 600)
            .Select(index => new FurionWatchdogTimeoutRecord("alpha", "activate", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), FurionWatchdogDisposition.Abandoned, true, timestamp.AddSeconds(index)))
            .ToArray();
        var store = new StubWatchdogStore { Timeouts = [.. timeouts] };
        var controller = new ObservabilityController(new FixedEventBuffer(), new FixedLogBuffer(), new RecordingEventBus(), store, null!, null!);

        var result = controller.Metrics();

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxMetricsRow>())!;
        await Assert.That(body.Watchdog.Timeouts).IsEqualTo(600);
    }

    /// <summary>
    /// 验证看门狗明细默认返回上限为 100
    /// </summary>
    [Test]
    public async Task WatchdogDetail_DefaultLimit_IsHundred()
    {
        var parameter = typeof(ObservabilityController).GetMethod(nameof(ObservabilityController.WatchdogDetail))!
            .GetParameters().Single(candidate => candidate.Name == "limit");

        await Assert.That(parameter.HasDefaultValue).IsTrue();
        await Assert.That((int)parameter.DefaultValue!).IsEqualTo(100);
    }

    /// <summary>
    /// 空事件缓冲
    /// </summary>
    private sealed class FixedEventBuffer : IFurionEventBuffer
    {
        /// <inheritdoc />
        public int Count => 0;

        /// <inheritdoc />
        public bool CaptureEnabled => false;

        /// <inheritdoc />
        public (IReadOnlyList<FurionEventRecord> Items, int Total) Query(string? pluginId, string? eventType, LogLevel? level, int page, int pageSize) => ([], 0);
    }

    /// <summary>
    /// 空日志缓冲
    /// </summary>
    private sealed class FixedLogBuffer : IFurionLogBuffer
    {
        /// <inheritdoc />
        public int Count => 0;

        /// <inheritdoc />
        public (IReadOnlyList<FurionLogRecord> Items, int Total) Query(LogLevel? level, string? category, string? search, int page, int pageSize) => ([], 0);
    }

    /// <summary>
    /// 测试用看门狗观测存储
    /// </summary>
    private sealed class StubWatchdogStore : IFurionWatchdogMonitorStore
    {
        /// <summary>
        /// 超时记录
        /// </summary>
        public List<FurionWatchdogTimeoutRecord> Timeouts { get; init; } = [];

        /// <summary>
        /// 执行中守卫记录
        /// </summary>
        public List<FurionWatchdogGuardRecord> Guards { get; init; } = [];

        /// <inheritdoc />
        public void RecordTimeout(FurionWatchdogTimeoutRecord record)
        {
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionWatchdogTimeoutRecord> QueryTimeouts(FurionWatchdogTimeoutQuery query) =>
            [.. Timeouts
                .Where(record => string.IsNullOrEmpty(query.PluginId) || string.Equals(record.PluginId, query.PluginId, StringComparison.Ordinal))
                .Take(query.Limit)];

        /// <inheritdoc />
        public int CountTimeouts() => Timeouts.Count;

        /// <inheritdoc />
        public string? RegisterGuard(FurionWatchdogGuardRecord guard) => null;

        /// <inheritdoc />
        public void CompleteGuard(string? guardToken)
        {
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionWatchdogGuardRecord> GetGuards(string? pluginId) =>
            [.. Guards.Where(record => string.IsNullOrEmpty(pluginId) || string.Equals(record.PluginId, pluginId, StringComparison.Ordinal))];

        /// <inheritdoc />
        public void Remove(string pluginId)
        {
        }
    }
}
