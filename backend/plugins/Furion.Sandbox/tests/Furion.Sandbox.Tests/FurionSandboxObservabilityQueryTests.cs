// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnostics;
using Furion.Discovery;
using Furion.Events;
using Furion.Events.Records;
using Furion.Hosting;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 观测控制器查询过滤测试
/// </summary>
/// <remarks>
/// 过滤只在缓冲查询里发生一次。
/// 缓冲返回的条目原样进入响应。
/// </remarks>
public sealed class FurionSandboxObservabilityQueryTests
{
    /// <summary>
    /// 验证查询过滤只发生一次
    /// </summary>
    [Test]
    public async Task Query_PassesFilterOnce()
    {
        var records = new[]
        {
            new FurionEventRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "alpha", "Furion.Tests.AlphaEvent", LogLevel.Information, "alpha event", null),
            new FurionEventRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "beta", "Furion.Tests.BetaEvent", LogLevel.Information, "beta event", null)
        };
        var buffer = new CountingEventBuffer(records);
        var controller = new ObservabilityController(buffer, null!, null!, null!, new StubLifecycleAdministration(), null!);

        var result = controller.Events("alpha", "Furion.Tests.AlphaEvent", null, 1);

        var ok = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        var body = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxEventListRow>())!;
        await Assert.That(buffer.Queries).HasSingleItem()
            .Because("the controller must call the buffer query once; a second Where over Items would double-filter.");
        await Assert.That(buffer.Queries[0].PluginId).IsEqualTo("alpha");
        await Assert.That(buffer.Queries[0].EventType).IsEqualTo("Furion.Tests.AlphaEvent");
        await Assert.That(buffer.Queries[0].Level).IsNull();
        await Assert.That(buffer.Queries[0].Page).IsEqualTo(1);
        await Assert.That(buffer.Queries[0].PageSize).IsEqualTo(20);
        await Assert.That(body.Items).Count().IsEqualTo(2)
            .Because("items returned by the buffer must be used as-is; re-filtering by pluginId or eventType would drop a row.");
        await Assert.That(body.Total).IsEqualTo(2);
    }

    /// <summary>
    /// 验证事件类型过滤只返回匹配类型的行
    /// </summary>
    [Test]
    public async Task Events_EventTypeFilter_ReturnsOnlyMatchingRows()
    {
        var records = new[]
        {
            new FurionEventRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "alpha", "Furion.Tests.AlphaEvent", LogLevel.Information, "alpha event", null),
            new FurionEventRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "alpha", "Furion.Tests.BetaEvent", LogLevel.Information, "beta event", null)
        };
        var buffer = new FilteringEventBuffer(records);
        var controller = new ObservabilityController(buffer, null!, null!, null!, new StubLifecycleAdministration(), null!);

        var result = controller.Events(null, "Furion.Tests.AlphaEvent", null, 1);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxEventListRow>())!;
        var row = (await Assert.That(body.Items).HasSingleItem())!;
        await Assert.That(row.EventType).IsEqualTo("Furion.Tests.AlphaEvent");
        await Assert.That(body.Total).IsEqualTo(1);
    }

    /// <summary>
    /// 验证响应回显采集开关的真假两种状态
    /// </summary>
    [Test]
    public async Task Events_ExposesCaptureEnabled()
    {
        var records = new[]
        {
            new FurionEventRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, "alpha", "Furion.Tests.AlphaEvent", LogLevel.Information, "alpha event", null)
        };

        foreach (var captureEnabled in new[] { true, false })
        {
            var buffer = new CountingEventBuffer(records, captureEnabled);
            var controller = new ObservabilityController(buffer, null!, null!, null!, new StubLifecycleAdministration(), null!);

            var result = controller.Events(null, null, null, 1);

            var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxEventListRow>())!;
            await Assert.That(body.CaptureEnabled).IsEqualTo(captureEnabled);
        }
    }

    /// <summary>
    /// 验证响应把发布者与目标插件分开返回
    /// </summary>
    [Test]
    public async Task Events_ExposesPublisherAndTargetPlugin()
    {
        var records = new[]
        {
            new FurionEventRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, FurionDefaults.BrainId, "Furion.Plugins.Registry.Events.FurionPluginActivatedEvent", LogLevel.Information, "activated", null, "demo")
        };
        var buffer = new CountingEventBuffer(records);
        var controller = new ObservabilityController(buffer, null!, null!, null!, new StubLifecycleAdministration(), null!);

        var result = controller.Events(null, null, null, 1);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxEventListRow>())!;
        var row = (await Assert.That(body.Items).HasSingleItem())!;
        await Assert.That(row.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(row.TargetPluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证非法级别文本按不过滤处理
    /// </summary>
    /// <param name="level">非法级别文本</param>
    [Test]
    [Arguments("1")]
    [Arguments("999")]
    [Arguments("not-a-level")]
    public async Task Events_InvalidLevel_DoesNotFilter(string level)
    {
        var buffer = new CountingEventBuffer([]);
        var controller = new ObservabilityController(buffer, null!, null!, null!, new StubLifecycleAdministration(), null!);

        var result = controller.Events(null, null, level, 1);

        _ = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        await Assert.That(buffer.Queries).HasSingleItem();
        await Assert.That(buffer.Queries[0].Level).IsNull();
    }

    /// <summary>
    /// 验证级别名称按忽略大小写解析
    /// </summary>
    [Test]
    public async Task Events_LevelName_IgnoresCase()
    {
        var buffer = new CountingEventBuffer([]);
        var controller = new ObservabilityController(buffer, null!, null!, null!, new StubLifecycleAdministration(), null!);

        _ = controller.Events(null, null, "warning", 1);

        await Assert.That(buffer.Queries).HasSingleItem();
        await Assert.That(buffer.Queries[0].Level).IsEqualTo(LogLevel.Warning);
    }

    /// <summary>
    /// 验证日志级别同样拒绝数字与未定义值
    /// </summary>
    /// <param name="level">级别文本</param>
    /// <param name="expected">期望传给缓冲的级别</param>
    [Test]
    [Arguments("1", null)]
    [Arguments("999", null)]
    [Arguments("debug", LogLevel.Debug)]
    public async Task Logs_LevelText_OnlyAcceptsDefinedNames(string level, LogLevel? expected)
    {
        var buffer = new CountingLogBuffer();
        var controller = new ObservabilityController(null!, buffer, null!, null!, null!, null!);

        var result = controller.Logs(level, null, 1);

        _ = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        await Assert.That(buffer.Levels).HasSingleItem();
        await Assert.That(buffer.Levels[0]).IsEqualTo(expected);
    }

    /// <summary>
    /// 记录查询级别并返回空结果的日志缓冲
    /// </summary>
    private sealed class CountingLogBuffer : IFurionLogBuffer
    {
        /// <summary>
        /// 已发生的查询级别
        /// </summary>
        public List<LogLevel?> Levels { get; } = [];

        /// <inheritdoc />
        public int Count => 0;

        /// <inheritdoc />
        public (IReadOnlyList<FurionLogRecord> Items, int Total) Query(LogLevel? level, string? category, string? search, int page, int pageSize)
        {
            Levels.Add(level);
            return ([], 0);
        }
    }

    /// <summary>
    /// 记录查询条件并按原样返回固定条目的缓冲
    /// </summary>
    /// <param name="records">固定返回的条目</param>
    /// <param name="captureEnabled">采集开关状态，默认真</param>
    private sealed class CountingEventBuffer(IReadOnlyList<FurionEventRecord> records, bool captureEnabled = true) : IFurionEventBuffer
    {
        /// <summary>
        /// 已发生的查询调用
        /// </summary>
        public List<QueryCall> Queries { get; } = [];

        /// <inheritdoc />
        public int Count => records.Count;

        /// <inheritdoc />
        public bool CaptureEnabled => captureEnabled;

        /// <inheritdoc />
        public (IReadOnlyList<FurionEventRecord> Items, int Total) Query(string? pluginId, string? eventType, LogLevel? level, int page, int pageSize)
        {
            Queries.Add(new QueryCall(pluginId, eventType, level, page, pageSize));
            return (records, records.Count);
        }
    }

    /// <summary>
    /// 按事件类型过滤固定条目的缓冲
    /// </summary>
    /// <param name="records">固定返回的条目</param>
    private sealed class FilteringEventBuffer(IReadOnlyList<FurionEventRecord> records) : IFurionEventBuffer
    {
        /// <inheritdoc />
        public int Count => records.Count;

        /// <inheritdoc />
        public bool CaptureEnabled => true;

        /// <inheritdoc />
        public (IReadOnlyList<FurionEventRecord> Items, int Total) Query(string? pluginId, string? eventType, LogLevel? level, int page, int pageSize)
        {
            var matched = records
                .Where(record => eventType is null || string.Equals(record.EventType, eventType, StringComparison.Ordinal))
                .ToArray();
            return (matched, matched.Length);
        }
    }

    /// <summary>
    /// 一次查询调用的条件快照
    /// </summary>
    /// <param name="PluginId">插件标识过滤</param>
    /// <param name="EventType">事件类型过滤</param>
    /// <param name="Level">级别过滤</param>
    /// <param name="Page">页码</param>
    /// <param name="PageSize">每页条数</param>
    private sealed record QueryCall(string? PluginId, string? EventType, LogLevel? Level, int Page, int PageSize);

    /// <summary>
    /// 只提供已安装清单的生命周期管理面桩
    /// </summary>
    /// <remarks>
    /// 观测动作只读取运行面记录，未覆盖时取接口默认的已安装记录。
    /// 其余管理能力一律不支持。
    /// </remarks>
    private sealed class StubLifecycleAdministration : IFurionPluginLifecycleAdministration
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => [];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => throw new NotSupportedException("The stub does not track installed state.");

        /// <inheritdoc />
        public bool IsActive(string pluginId) => throw new NotSupportedException("The stub does not track active state.");

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => throw new NotSupportedException("The stub does not track records.");

        /// <inheritdoc />
        public string GetPublicPrefix(string pluginId) => throw new NotSupportedException("The stub has no public prefix.");

        /// <inheritdoc />
        public string GetFrontendPrefix(string pluginId) => throw new NotSupportedException("The stub has no frontend prefix.");

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => throw new NotSupportedException("The stub has no dependency graph.");

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => throw new NotSupportedException("The stub has no pending restarts.");

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => throw new NotSupportedException("The stub has no pending cleanup.");

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginCleanupDeadLetter> AbandonedCleanups => throw new NotSupportedException("The stub has no abandoned cleanups.");

        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not initialize.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not install packages.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UpgradeAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not upgrade packages.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not uninstall plugins.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not enable plugins.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not disable plugins.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> ReloadAsync(string pluginId, FurionReloadOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not reload plugins.");

        /// <inheritdoc />
        public Task ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken = default) => throw new NotSupportedException("The stub does not provision licenses.");
    }

    /// <summary>
    /// 验证发现响应返回可过滤的插件标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Discovery_ExposesFilterablePluginIds(CancellationToken cancellationToken)
    {
        var pluginRecord = new FurionPluginRecord
        {
            PluginId = "alpha",
            Manifest = new FurionPluginManifest { Id = "alpha", Name = "Alpha", Version = "1.0.0" },
            State = FurionPluginState.Enabled,
            InstallPath = "/tmp/alpha",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        };
        var store = new StubDiscoveryStore
        {
            Summary = new FurionDiscoverySummary(1, 1, 0, 0, DateTimeOffset.UnixEpoch),
            Records =
            [
                new FurionDiscoveryRecord(
                    "beta",
                    "endpoint",
                    "Demo.Contract",
                    "Demo.Implementation",
                    "Demo",
                    FurionDiscoveryDeclarationKind.Attribute,
                    FurionDiscoveryStatus.Active,
                    null,
                    DateTimeOffset.UnixEpoch)
            ]
        };
        var controller = new ObservabilityController(
            null!,
            null!,
            null!,
            null!,
            new StubPluginAdministration { RunningRecords = [pluginRecord] },
            store);

        var result = await controller.Discovery(null, cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxDiscoveryRow>())!;
        await Assert.That(body.Plugins).Count().IsEqualTo(3);
        await Assert.That(body.Plugins).Contains("alpha");
        await Assert.That(body.Plugins).Contains("beta");
        await Assert.That(body.Plugins).Contains(FurionDefaults.BrainId);
    }

    /// <summary>
    /// 测试用发现记录存储
    /// </summary>
    private sealed class StubDiscoveryStore : IFurionDiscoveryStore
    {
        /// <summary>
        /// 汇总结果
        /// </summary>
        public FurionDiscoverySummary Summary { get; init; } = new(0, 0, 0, 0, DateTimeOffset.UnixEpoch);

        /// <summary>
        /// 发现记录
        /// </summary>
        public IReadOnlyList<FurionDiscoveryRecord> Records { get; init; } = [];

        /// <inheritdoc />
        public Task WriteAsync(FurionDiscoveryRecord record, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task SupersedeAsync(string pluginId, string contractTypeName, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task RemoveAsync(string pluginId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public ValueTask<IReadOnlyList<FurionDiscoveryRecord>> QueryAsync(FurionDiscoveryQuery query, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Records);

        /// <inheritdoc />
        public ValueTask<FurionDiscoverySummary> SummarizeAsync(string? pluginId, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Summary);
    }
}
