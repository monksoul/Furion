// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Watchdog;
using Microsoft.AspNetCore.Mvc;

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
