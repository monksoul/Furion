// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 卸载残留诊断器测试
/// </summary>
/// <remarks>
/// 残留指插件卸载后没有回收干净的装载上下文与资源。
/// 探针是检查残留的一小段代码，挂死或抛异常时按限时跳过。
/// </remarks>
public sealed class FurionPluginResidueDiagnoserTests
{
    /// <summary>
    /// 验证挂死探针被如实报成未知而不是干净
    /// </summary>
    /// <remarks>
    /// 探针没跑完不等于没有残留，报告必须写明探针未跑完。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_HungProbe_ReportsUnknownNotClean(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([new HungProbe()], TimeSpan.FromMilliseconds(50), out _);
        var context = new AssemblyLoadContext("hung-probe", isCollectible: true);
        var weak = new WeakReference<AssemblyLoadContext>(context);
        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.hung-probe", weak, cancellationToken: cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.LeakSuspected);
            await Assert.That(report.IsClean).IsFalse();
            await Assert.That(report.Leaks).IsEmpty();
            await Assert.That(report.SuspectedCauses.Any(cause => cause.Contains(HungProbe.SourceName, StringComparison.Ordinal))).IsTrue();
            await Assert.That(report.SuspectedCauses.Any(cause => cause.Contains("did not complete", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证返回未知结局的探针报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_IncompleteOutcomeProbe_ReportsUnknownWithoutThrowing(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([new IncompleteOutcomeProbe()], TimeSpan.FromSeconds(1), out _);
        var context = new AssemblyLoadContext("incomplete-outcome-probe", isCollectible: true);
        var weak = new WeakReference<AssemblyLoadContext>(context);
        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.incomplete-outcome", weak, cancellationToken: cancellationToken);

            await Assert.That(report.Probes.Single().Source).IsEqualTo(IncompleteOutcomeProbe.SourceName);
            await Assert.That(report.Probes.Single().Status).IsEqualTo(FurionPluginResidueProbeStatus.Unknown);
            await Assert.That(report.Leaks).IsEmpty();
            await Assert.That(report.SuspectedCauses.Any(cause => cause.Contains(IncompleteOutcomeProbe.SourceName, StringComparison.Ordinal))).IsTrue();
            await Assert.That(report.SuspectedCauses.Any(cause => cause.Contains("did not complete", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证撤销待重启条目时同步清除陈旧残留报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_RevokedUnloadRestart_ClearsStaleResidueReport(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp();
        await furionApp.StartAsync("http://127.0.0.1:0", cancellationToken);
        var registry = (FurionPluginRegistry)furionApp.Registry;
        var ledger = furionApp.App.Services.GetRequiredService<FurionPendingLedger>();
        var diagnoser = furionApp.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>();
        var context = new AssemblyLoadContext("revoked-pending", isCollectible: true);
        var contextReference = new WeakReference<AssemblyLoadContext>(context);
        try
        {
            _ = await diagnoser.RecordUnloadRestartPendingAsync("plugin.revoked", contextReference, cancellationToken);
            await Assert.That(diagnoser.Find("plugin.revoked")?.Status).IsEqualTo(FurionPluginResidueStatus.RestartPending);
            ledger.RegisterRestart("plugin.revoked", "1.0.0", FurionDefaults.PendingRestartReasonUnload);

            await registry.SweepPendingCleanupAsync(cancellationToken);

            await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == "plugin.revoked");
            await Assert.That(diagnoser.Find("plugin.revoked")).IsNull();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 挂死到限时之外的探针
    /// </summary>
    private sealed class HungProbe : IFurionPluginResidueProbe
    {
        /// <summary>
        /// 探针标识
        /// </summary>
        public const string SourceName = "hung-probe";

        /// <inheritdoc />
        public string Source => SourceName;

        /// <inheritdoc />
        public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
        {
            using var hangGate = new ManualResetEventSlim(false);
            hangGate.Wait(TimeSpan.FromMilliseconds(500));
            return null;
        }
    }

    /// <summary>
    /// 验证上下文已回收且探针无残留时报告干净
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_CollectedContext_ReturnsClean(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);
        var dead = new WeakReference<AssemblyLoadContext>(null!);

        var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.clean", dead, cancellationToken: cancellationToken);

        await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
        await Assert.That(report.LoadContextReclaimed).IsTrue();
        await Assert.That(report.IsClean).IsTrue();
        await Assert.That(report.Leaks).IsEmpty();
    }

    /// <summary>
    /// 验证无装载上下文时报告不适用回收判定
    /// </summary>
    /// <remarks>
    /// 无装载上下文不等于零残留，报告不得报成干净。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_NoLoadContext_ReturnsNotApplicable(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);

        var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.no-context", null, cancellationToken: cancellationToken);

        await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.NoLoadContext);
        await Assert.That(report.LoadContextReclaimed).IsFalse();
        await Assert.That(report.IsClean).IsFalse();
        await Assert.That(report.Leaks).IsEmpty();
    }

    /// <summary>
    /// 验证隔离的装载上下文获得待重启残留报告
    /// </summary>
    /// <remarks>
    /// 看门狗超时放弃等待后，探针仍要给出钉根来源。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task QuarantinedActivation_ProducesRestartPendingReport(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);
        var alive = AliveContext(out var context);
        try
        {
            FurionPluginRuntimeHost.PublishQuarantineDiagnosis(diagnoser, "plugin.quarantined", alive, NullLogger.Instance);

            await TestWait.WaitUntilAsync(() => diagnoser.Find("plugin.quarantined") is not null, TimeSpan.FromSeconds(10), cancellationToken);

            var report = diagnoser.Find("plugin.quarantined");
            await Assert.That(report).IsNotNull().Because("a quarantined plugin must publish a residue report");
            await Assert.That(report!.Status).IsEqualTo(FurionPluginResidueStatus.RestartPending);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证上下文存活且探针报残留时给出疑似泄漏
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_AliveContextWithProbeLeak_ReturnsLeakSuspected(CancellationToken cancellationToken)
    {
        var leak = new FurionPluginResidueLeak(FurionPluginResidueSources.DynamicServices, "fix it", 2);
        var diagnoser = BuildDiagnoser([new StubResidueProbe(FurionPluginResidueSources.DynamicServices, _ => leak)], TimeSpan.FromSeconds(5), out _);
        var alive = AliveContext(out var context);

        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.leak", alive, cancellationToken: cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.LeakSuspected);
            await Assert.That(report.LoadContextReclaimed).IsFalse();
            await Assert.That(report.IsClean).IsFalse();
            var found = (await Assert.That(report.Leaks).HasSingleItem())!;
            await Assert.That(found.Source).IsEqualTo(FurionPluginResidueSources.DynamicServices);
            await Assert.That(found.RetainedCount).IsEqualTo(2);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证报告逐个记录探针结论并区分三种状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_ReportsProbeCoverage(CancellationToken cancellationToken)
    {
        var clean = new StubResidueProbe(FurionPluginResidueSources.Endpoints, _ => null);
        var leak = new StubResidueProbe(FurionPluginResidueSources.DynamicServices, _ => new FurionPluginResidueLeak(FurionPluginResidueSources.DynamicServices, "fix services", 1));
        var failed = new StubResidueProbe("broken-probe", _ => throw new InvalidOperationException("boom"));
        var diagnoser = BuildDiagnoser([clean, leak, failed], TimeSpan.FromSeconds(5), out _);
        var alive = AliveContext(out var context);

        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.coverage", alive, cancellationToken: cancellationToken);

            await Assert.That(report.Probes).Count().IsEqualTo(3);
            await Assert.That(report.Probes.Single(probe => probe.Source == FurionPluginResidueSources.Endpoints).Status).IsEqualTo(FurionPluginResidueProbeStatus.Clean);
            await Assert.That(report.Probes.Single(probe => probe.Source == FurionPluginResidueSources.DynamicServices).Status).IsEqualTo(FurionPluginResidueProbeStatus.Leak);
            await Assert.That(report.Probes.Single(probe => probe.Source == "broken-probe").Status).IsEqualTo(FurionPluginResidueProbeStatus.Failed);
            await Assert.That(report.SuspectedCauses.Any(cause => cause.Contains("Probed source results", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证上下文存活无已知持有源时给出根因与指引
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_AliveContextWithoutKnownLeak_ReportsSuspectedCausesAndHint(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);
        var alive = AliveContext(out var context);

        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.unknown", alive, cancellationToken: cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.LeakSuspected);
            await Assert.That(report.Leaks).IsEmpty();
            await Assert.That(report.SuspectedCauses).IsNotEmpty();
            await Assert.That(string.IsNullOrWhiteSpace(report.DeepDiagnosisHint)).IsFalse();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证探针抛异常时被跳过且不影响诊断
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ProbeThrows_IsSkippedAndOtherProbesRun(CancellationToken cancellationToken)
    {
        var throwing = new StubResidueProbe("throwing", _ => throw new InvalidOperationException("boom"));
        var healthy = new StubResidueProbe(FurionPluginResidueSources.Endpoints, _ => new FurionPluginResidueLeak(FurionPluginResidueSources.Endpoints, "fix endpoints", 1));
        var diagnoser = BuildDiagnoser([throwing, healthy], TimeSpan.FromSeconds(5), out _);
        var alive = AliveContext(out var context);

        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.throw", alive, cancellationToken: cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.LeakSuspected);
            var found = (await Assert.That(report.Leaks).HasSingleItem())!;
            await Assert.That(found.Source).IsEqualTo(FurionPluginResidueSources.Endpoints);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证探针挂死时限时跳过且其余探针仍执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ProbeHangs_IsSkippedWithoutBlocking(CancellationToken cancellationToken)
    {
        using var gate = new ManualResetEventSlim(false);
        var hanging = new BlockingResidueProbe(gate);
        var healthy = new StubResidueProbe(FurionPluginResidueSources.HealthChecks, _ => new FurionPluginResidueLeak(FurionPluginResidueSources.HealthChecks, "fix health", 1));
        var diagnoser = BuildDiagnoser([hanging, healthy], TimeSpan.FromMilliseconds(100), out _);
        var alive = AliveContext(out var context);

        try
        {
            var task = diagnoser.DiagnoseHotUnloadAsync("plugin.hang", alive, cancellationToken: cancellationToken);
            var report = await task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.LeakSuspected);
            var found = (await Assert.That(report.Leaks).HasSingleItem())!;
            await Assert.That(found.Source).IsEqualTo(FurionPluginResidueSources.HealthChecks);
        }
        finally
        {
            gate.Set();
            context.Unload();
        }
    }

    /// <summary>
    /// 验证多个挂死探针并发执行而不是逐个累加等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_MultipleHangingProbes_RunWithinSingleProbeTimeout(CancellationToken cancellationToken)
    {
        var gates = new[] { new ManualResetEventSlim(false), new ManualResetEventSlim(false), new ManualResetEventSlim(false) };
        var hanging = gates.Select(static gate => (IFurionPluginResidueProbe)new BlockingResidueProbe(gate)).ToArray();
        var diagnoser = BuildDiagnoser(hanging, TimeSpan.FromMilliseconds(400), out _);
        var alive = AliveContext(out var context);
        try
        {
            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.hang.many", alive, collectGarbage: false, cancellationToken);

            await Assert.That(report.LoadContextReclaimed).IsFalse();
            await Assert.That(report.Probes).All(probe => probe.Status == FurionPluginResidueProbeStatus.Failed);
            await Assert.That(report.Elapsed).IsLessThan(TimeSpan.FromMilliseconds(900))
                .Because("hanging probes must run concurrently instead of adding one probe timeout per probe.");
        }
        finally
        {
            foreach (var gate in gates)
            {
                gate.Set();
                gate.Dispose();
            }

            context.Unload();
        }
    }

    /// <summary>
    /// 验证钉住的上下文不触发无节流全量回收
    /// </summary>
    /// <remarks>
    /// 收尾复核只允许走受 3 秒节流约束的压缩回收。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PinnedUnload_BoundedCollections(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);
        var alive = AliveContext(out var context);
        try
        {
            FurionPluginUnloadCollection.ResetImmediateCallCount();

            var report = await diagnoser.RecordUnloadRestartPendingAsync("plugin.pinned", alive, cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.RestartPending);
            await Assert.That(report.LoadContextReclaimed).IsFalse();
            await Assert.That(FurionPluginUnloadCollection.ImmediateCallCount).IsEqualTo(0)
                .Because("The unload tail must not run unthrottled full collections; the reclamation window already probed and only the throttled compaction may run here.");
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证清除后不返回该插件报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Clear_RemovesReport(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);
        await diagnoser.DiagnoseHotUnloadAsync("plugin.clear", contextReference: null, cancellationToken: cancellationToken);

        diagnoser.Clear("plugin.clear");

        await Assert.That(diagnoser.Find("plugin.clear")).IsNull();
    }

    /// <summary>
    /// 验证报告超上限时淘汰最旧报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reports_EvictOldestBeyondLimit(CancellationToken cancellationToken)
    {
        var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _);
        var total = FurionPluginResidueDiagnoser.MaxReports + 25;

        for (var index = 0; index < total; index++)
        {
            await diagnoser.DiagnoseHotUnloadAsync($"plugin.{index}", contextReference: null, cancellationToken: cancellationToken);
        }

        await Assert.That(diagnoser.Reports).Count().IsEqualTo(FurionPluginResidueDiagnoser.MaxReports);
        await Assert.That(diagnoser.Find("plugin.0")).IsNull();
        await Assert.That(diagnoser.Find($"plugin.{total - 1}")).IsNotNull();
    }

    /// <summary>
    /// 验证诊断结束发布携带状态和残留数的事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_PublishesResidueEvent(CancellationToken cancellationToken)
    {
        var received = new TaskCompletionSource<FurionPluginUnloadResidueDiagnosedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var leakProbe = new StubResidueProbe(FurionPluginResidueSources.EventSubscriptions, _ => new FurionPluginResidueLeak(FurionPluginResidueSources.EventSubscriptions, "fix events", 4));
        var diagnoser = BuildDiagnoser([leakProbe], TimeSpan.FromSeconds(5), out var bus);
        using var subscription = bus.Subscribe<FurionPluginUnloadResidueDiagnosedEvent>((@event, _) =>
        {
            received.TrySetResult(@event);
            return Task.CompletedTask;
        });
        var alive = AliveContext(out var context);

        try
        {
            await diagnoser.DiagnoseHotUnloadAsync("plugin.event", alive, cancellationToken: cancellationToken);
            var @event = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            await Assert.That(@event.PluginId).IsEqualTo("plugin.event");
            await Assert.That(@event.Status).IsEqualTo(FurionPluginResidueStatus.LeakSuspected);
            await Assert.That(@event.LeakCount).IsEqualTo(1);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证残留报告不允许外部改写旧版本副本标记
    /// </summary>
    /// <remarks>
    /// 旧版本副本标记由诊断器在登记报告时写入。
    /// 报告是诊断结论，持有报告的调用方只能读。
    /// </remarks>
    [Test]
    public async Task ResidueReport_StaleBackup_HasNoPublicSetter()
    {
        var property = typeof(FurionPluginResidueReport).GetProperty(nameof(FurionPluginResidueReport.StaleBackup), BindingFlags.Public | BindingFlags.Instance);

        await Assert.That(property).IsNotNull();
        await Assert.That(property!.GetSetMethod()).IsNull();
    }

    /// <summary>
    /// 验证上下文已回收但留有备份时报告副本残留
    /// </summary>
    /// <remarks>
    /// 旧版本副本不需要重启宿主，报告用独立标记说明，不升级为待重启。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_CollectedContextWithBackup_ReportsStaleBackup(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(directory));
            var backupRoot = Path.Combine(directory, "furion-plugins", ".backup");
            Directory.CreateDirectory(Path.Combine(backupRoot, "plugin.backup.0123456789abcdef0123456789abcdef"));
            var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _, storage);
            var dead = new WeakReference<AssemblyLoadContext>(null!);

            var report = await diagnoser.DiagnoseHotUnloadAsync("plugin.backup", dead, cancellationToken: cancellationToken);

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
            await Assert.That(report.LoadContextReclaimed).IsTrue();
            await Assert.That(report.StaleBackup).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证备份仍在时登记旧版本副本报告
    /// </summary>
    /// <remarks>
    /// 报告为已回收并带旧版本副本标记，不进入待重启清单。
    /// </remarks>
    [Test]
    public async Task RecordStaleBackup_BackupPresent_ReportsStaleBackup()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(directory));
            var backupRoot = Path.Combine(directory, "furion-plugins", ".backup");
            Directory.CreateDirectory(Path.Combine(backupRoot, "plugin.stale.0123456789abcdef0123456789abcdef"));
            var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _, storage);

            var report = diagnoser.RecordStaleBackup("plugin.stale");

            await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
            await Assert.That(report.LoadContextReclaimed).IsTrue();
            await Assert.That(report.StaleBackup).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证备份被清扫后旧版本副本报告被清除
    /// </summary>
    [Test]
    public async Task RefreshStaleBackupReports_BackupRemoved_ClearsReport()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(directory));
            var backupRoot = Path.Combine(directory, "furion-plugins", ".backup");
            var backupPath = Path.Combine(backupRoot, "plugin.refresh.0123456789abcdef0123456789abcdef");
            Directory.CreateDirectory(backupPath);
            var diagnoser = BuildDiagnoser([], TimeSpan.FromSeconds(5), out _, storage);

            _ = diagnoser.RecordStaleBackup("plugin.refresh");
            await Assert.That(diagnoser.Find("plugin.refresh")).IsNotNull();

            TestHelpers.TryDeleteDirectory(backupPath, wait: true);
            diagnoser.RefreshStaleBackupReports();

            await Assert.That(diagnoser.Find("plugin.refresh")).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 构造带指定探针集合的诊断器
    /// </summary>
    /// <param name="probes">残留探针</param>
    /// <param name="probeTimeout">探测超时</param>
    /// <param name="bus">事件总线</param>
    /// <param name="storage">插件存储，默认空时不注册备份探测</param>
    /// <returns>诊断器</returns>
    private static FurionPluginResidueDiagnoser BuildDiagnoser(IReadOnlyList<IFurionPluginResidueProbe> probes, TimeSpan probeTimeout, out FurionEventBus bus, IFurionPluginStorage? storage = null)
    {
        var eventBus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(eventBus);
        if (storage is not null)
        {
            services.AddSingleton(storage);
        }

        foreach (var probe in probes)
        {
            services.AddSingleton(probe);
        }

        services.AddSingleton(sp => new FurionPluginResidueDiagnoser(
            sp,
            eventBus,
            sp.GetRequiredService<ILogger<FurionPluginResidueDiagnoser>>(),
            TimeProvider.System,
            probeTimeout));
        bus = eventBus;
        return services.BuildServiceProvider().GetRequiredService<FurionPluginResidueDiagnoser>();
    }

    /// <summary>
    /// 创建一个保持存活的可回收装载上下文弱引用
    /// </summary>
    /// <param name="context">保持存活的装载上下文</param>
    private static WeakReference<AssemblyLoadContext> AliveContext(out AssemblyLoadContext context)
    {
        context = new AssemblyLoadContext("residue-test-alive", isCollectible: true);
        return new WeakReference<AssemblyLoadContext>(context);
    }

    /// <summary>
    /// 按脚本结果返回的残留探针假件
    /// </summary>
    /// <remarks>
    /// 实现残留探针契约，来源名与检查结果都由构造传入。
    /// </remarks>
    /// <param name="source">探针来源名</param>
    /// <param name="inspect">按插件标识返回泄漏样本的委托，空表示无泄漏</param>
    private sealed class StubResidueProbe(string source, Func<string, FurionPluginResidueLeak?> inspect) : IFurionPluginResidueProbe
    {
        /// <inheritdoc />
        public string Source => source;

        /// <inheritdoc />
        public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext) => inspect(pluginId);
    }

    /// <summary>
    /// 门闩释放前一直阻塞的残留探针假件
    /// </summary>
    /// <remarks>
    /// 检查方法等待门闩最多 30 秒。
    /// </remarks>
    /// <param name="gate">放行检查的信号门闩</param>
    private sealed class BlockingResidueProbe(ManualResetEventSlim gate) : IFurionPluginResidueProbe
    {
        /// <inheritdoc />
        public string Source => "blocking";

        /// <inheritdoc />
        public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
        {
            gate.Wait(TimeSpan.FromSeconds(30));
            return null;
        }
    }

    /// <summary>
    /// 返回未知结局的探针假件
    /// </summary>
    private sealed class IncompleteOutcomeProbe : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
    {
        /// <summary>
        /// 探针来源名
        /// </summary>
        public const string SourceName = "incomplete-outcome";

        /// <inheritdoc />
        public string Source => SourceName;

        /// <inheritdoc />
        public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext) => null;

        /// <inheritdoc />
        public FurionPluginResidueProbeOutcome InspectOutcome(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext) =>
            FurionPluginResidueProbeOutcome.Incomplete("runtime layout unavailable");
    }

    /// <summary>
    /// 验证状态干净但上下文未回收时不算零残留
    /// </summary>
    [Test]
    public async Task IsClean_RequiresReclaimedLoadContext()
    {
        var report = new FurionPluginResidueReport("plugin.partial", FurionPluginResidueStatus.Clean, DateTimeOffset.UtcNow, loadContextReclaimed: false);

        await Assert.That(report.IsClean).IsFalse();
    }

    /// <summary>
    /// 验证状态干净且上下文已回收时算零残留
    /// </summary>
    [Test]
    public async Task IsClean_ReclaimedLoadContext_ReturnsTrue()
    {
        var report = new FurionPluginResidueReport("plugin.clean", FurionPluginResidueStatus.Clean, DateTimeOffset.UtcNow, loadContextReclaimed: true);

        await Assert.That(report.IsClean).IsTrue();
    }
}
