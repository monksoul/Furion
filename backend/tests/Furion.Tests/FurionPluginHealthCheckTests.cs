// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件健康检查注册表与执行器的单元测试
/// </summary>
/// <remarks>
/// 覆盖检查项注册、聚合评估与内核健康检查。
/// 检查项挂死按超时记为不健康，卸载后装载上下文必须可回收。
/// </remarks>
public sealed class FurionPluginHealthCheckTests
{
    /// <summary>
    /// 验证注册表只登记公共非抽象检查项并剥离 <c>HealthCheck</c> 后缀
    /// </summary>
    [Test]
    public async Task Registry_ScansPublicChecks_AndStripsSuffix()
    {
        var registry = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading;
            using System.Threading.Tasks;
            namespace PluginHealth
            {
                public sealed class DiskHealthCheck : IHealthCheck
                {
                    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                        Task.FromResult(HealthCheckResult.Healthy("ok"));
                }

                internal sealed class HiddenHealthCheck : IHealthCheck
                {
                    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                        Task.FromResult(HealthCheckResult.Healthy());
                }

                public abstract class AbstractCheck : IHealthCheck
                {
                    public abstract Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token);
                }

                public sealed class NotACheck;
            }
            """;
        var assembly = CompileToContext("Furion.Health.Scope." + Guid.NewGuid().ToString("N"), source, out var context);
        try
        {
            registry.RegisterPlugin("p.disk", assembly, services, resources: null);

            var entry = (await Assert.That(registry.Snapshot("p.disk")).HasSingleItem())!;
            await Assert.That(entry.Name).IsEqualTo("p.disk/Disk");
        }
        finally
        {
            registry.RemovePlugin("p.disk");
            context.Unload();
        }
    }

    /// <summary>
    /// 验证重复注册先摘除旧桶，不产生重复条目
    /// </summary>
    [Test]
    public async Task Registry_Reregister_ReplacesBucket()
    {
        var registry = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        var first = CompileToContext("Furion.Health.First." + Guid.NewGuid().ToString("N"), CheckSource("FirstHealthCheck"), out var firstContext);
        var second = CompileToContext("Furion.Health.Second." + Guid.NewGuid().ToString("N"), CheckSource("SecondHealthCheck"), out var secondContext);
        try
        {
            registry.RegisterPlugin("p", first, services, resources: null);
            registry.RegisterPlugin("p", second, services, resources: null);

            var snapshot = registry.Snapshot("p");
            await Assert.That(snapshot).HasSingleItem();
            await Assert.That(snapshot[0].Name).IsEqualTo("p/Second");
        }
        finally
        {
            registry.RemovePlugin("p");
            firstContext.Unload();
            secondContext.Unload();
        }
    }

    /// <summary>
    /// 验证可释放检查项缺少资源桶时登记期直接失败
    /// </summary>
    [Test]
    public async Task Registry_DisposableCheckWithoutResources_Throws()
    {
        var registry = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        var assembly = CompileToContext("Furion.Health.NoBucket." + Guid.NewGuid().ToString("N"), DisposableCheckSource, out var context);
        try
        {
            await Assert.That(() => registry.RegisterPlugin("p", assembly, services, resources: null)).ThrowsExactly<InvalidOperationException>();
            await Assert.That(registry.Snapshot("p")).IsEmpty();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证交给资源桶托管的检查项摘除时不重复释放，随资源桶释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_TrackedCheck_DisposedWithResourcesAsync(CancellationToken cancellationToken)
    {
        var registry = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "p", TimeProvider.System);
        var assembly = CompileToContext("Furion.Health.Tracked." + Guid.NewGuid().ToString("N"), DisposableCheckSource, out var context);
        try
        {
            registry.RegisterPlugin("p", assembly, services, resources);

            registry.RemovePlugin("p");
            await Assert.That(ReadDisposeCount(assembly)).IsEqualTo(0);

            await resources.DisposeAllAsync(cancellationToken);
            await Assert.That(ReadDisposeCount(assembly)).IsEqualTo(1);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证检查项构造挂死时在启动限时内跳过
    /// </summary>
    [Test]
    public async Task Registry_HangingConstructor_SkippedWithinTimeout()
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class CtorHangHealthCheck : IHealthCheck
            {
                public static readonly ManualResetEventSlim Gate = new ManualResetEventSlim(false);
                public CtorHangHealthCheck() { Gate.Wait(System.TimeSpan.FromSeconds(30)); }
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) =>
                    Task.FromResult(HealthCheckResult.Healthy());
            } }
            """;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                StartupTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var registry = new FurionPluginHealthCheckRegistry(
            NullLogger<FurionPluginHealthCheckRegistry>.Instance, options, TimeProvider.System);
        using var services = new ServiceCollection().BuildServiceProvider();
        var assembly = CompileToContext("Furion.Health.CtorHang." + Guid.NewGuid().ToString("N"), source, out var context);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            registry.RegisterPlugin("p.ctorhang", assembly, services, resources: null);
            stopwatch.Stop();
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(10)).IsTrue().Because($"The hung constructor must be skipped within the configured 120ms timeout; actual elapsed {stopwatch.Elapsed.TotalSeconds:0.##}s");
            await Assert.That(registry.Snapshot("p.ctorhang")).IsEmpty();
        }
        finally
        {
            var gate = assembly.GetType("PluginHealth.CtorHangHealthCheck", throwOnError: true)!
                .GetField("Gate")!.GetValue(null) as ManualResetEventSlim;
            gate?.Set();
            context.Unload();
        }
    }

    /// <summary>
    /// 验证构造晚于激活限时的检查项不登记进资源台账
    /// </summary>
    /// <remarks>
    /// 超时只放弃本次激活，迟到实例不得登记为资源。
    /// 迟到实例就地释放，台账统一释放不得二次释放。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_LateConstructorCompletion_IsNotRegisteredAsResource(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System; using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class LateHealthCheck : IHealthCheck, IDisposable
            {
                public static readonly ManualResetEventSlim Gate = new ManualResetEventSlim(false);
                public static int Constructed;
                public static int DisposeCount;
                public LateHealthCheck() { Gate.Wait(System.TimeSpan.FromSeconds(30)); Interlocked.Exchange(ref Constructed, 1); }
                public void Dispose() => Interlocked.Increment(ref DisposeCount);
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) =>
                    Task.FromResult(HealthCheckResult.Healthy());
            } }
            """;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromMilliseconds(120) }
        };
        var registry = new FurionPluginHealthCheckRegistry(NullLogger<FurionPluginHealthCheckRegistry>.Instance, options, TimeProvider.System);
        using var services = new ServiceCollection().BuildServiceProvider();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "p.late", TimeProvider.System);
        var assembly = CompileToContext("Furion.Health.LateCtor." + Guid.NewGuid().ToString("N"), source, out var context);
        var type = assembly.GetType("PluginHealth.LateHealthCheck", throwOnError: true)!;
        var gate = (ManualResetEventSlim)type.GetField("Gate")!.GetValue(null)!;
        try
        {
            registry.RegisterPlugin("p.late", assembly, services, resources);
            await Assert.That(registry.Snapshot("p.late")).IsEmpty();

            gate.Set();
            for (var attempt = 0; attempt < 100 && (int)type.GetField("Constructed")!.GetValue(null)! == 0; attempt++)
            {
                await Task.Delay(20, cancellationToken);
            }

            await TestWait.WaitUntilAsync(() => ReadLateDisposeCount(type) == 1, TimeSpan.FromSeconds(5), cancellationToken);
            await Assert.That(ReadLateDisposeCount(type)).IsEqualTo(1)
                .Because("A check whose constructor finished after the activation timeout must be released on the spot, not registered as a plugin resource.");

            await resources.DisposeAllAsync(cancellationToken);
            await Assert.That(ReadLateDisposeCount(type)).IsEqualTo(1)
                .Because("The late instance never entered the resource ledger, so ledger disposal must not dispose it again.");
        }
        finally
        {
            gate.Set();
            context.Unload();
        }
    }

    /// <summary>
    /// 验证构造线程先取得归属时由超时侧释放
    /// </summary>
    [Test]
    public async Task Admission_ConstructorAdmitsFirst_AbandonReturnsInstance()
    {
        var admission = new FurionHealthCheckAdmission();
        var check = new StubHealthCheck();

        await Assert.That(admission.TryAdmit(check)).IsTrue();
        await Assert.That(admission.Admitted).IsSameReferenceAs(check);
        await Assert.That(admission.TryAbandon()).IsSameReferenceAs(check);
        await Assert.That(admission.Admitted).IsNull();
    }

    /// <summary>
    /// 验证超时侧先撤销时构造线程拿不到归属
    /// </summary>
    [Test]
    public async Task Admission_AbandonFirst_RejectsLateConstructor()
    {
        var admission = new FurionHealthCheckAdmission();

        await Assert.That(admission.TryAbandon()).IsNull();
        await Assert.That(admission.TryAdmit(new StubHealthCheck())).IsFalse();
        await Assert.That(admission.Admitted).IsNull();
    }

    /// <summary>
    /// 验证超时撤销与构造交错时实例不漏释放
    /// </summary>
    /// <remarks>
    /// 构造线程取得归属后超时侧必须拿到实例去释放。
    /// 构造线程没取得归属时由构造线程就地释放。
    /// 两种结局都不允许出现无人释放的实例。
    /// </remarks>
    [Test]
    public async Task Admission_InterleavedAbandonAndAdmit_NeverLeaksOwnership()
    {
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            var admission = new FurionHealthCheckAdmission();
            var check = new StubHealthCheck();
            var admitted = false;
            var abandoned = false;
            var constructor = Task.Run(() => admitted = admission.TryAdmit(check));
            var timeout = Task.Run(() => abandoned = admission.TryAbandon() is not null);
            await Task.WhenAll(constructor, timeout);

            await Assert.That(admitted && !abandoned).IsFalse()
                .Because($"attempt {attempt}: an admitted instance was left without an owner");
        }
    }

    /// <summary>
    /// 验证超时与构造同刻时迟到实例只释放一次
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_TimeoutAndConstructorAtSameMoment_ReleasesLateInstance(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System; using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class RaceHealthCheck : IHealthCheck, IDisposable
            {
                public static readonly ManualResetEventSlim Entered = new ManualResetEventSlim(false);
                public static readonly ManualResetEventSlim Release = new ManualResetEventSlim(false);
                public static int Constructed;
                public static int DisposeCount;
                public RaceHealthCheck() { Entered.Set(); Release.Wait(System.TimeSpan.FromSeconds(10)); Interlocked.Exchange(ref Constructed, 1); }
                public void Dispose() => Interlocked.Increment(ref DisposeCount);
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) =>
                    Task.FromResult(HealthCheckResult.Healthy());
            } }
            """;
        var timeProvider = new FakeTimeProvider();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromSeconds(1) }
        };
        var registry = new FurionPluginHealthCheckRegistry(NullLogger<FurionPluginHealthCheckRegistry>.Instance, options, timeProvider);
        using var services = new ServiceCollection().BuildServiceProvider();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "p.race", timeProvider);
        var assembly = CompileToContext("Furion.Health.Race." + Guid.NewGuid().ToString("N"), source, out var context);
        var type = assembly.GetType("PluginHealth.RaceHealthCheck", throwOnError: true)!;
        var entered = (ManualResetEventSlim)type.GetField("Entered")!.GetValue(null)!;
        var release = (ManualResetEventSlim)type.GetField("Release")!.GetValue(null)!;
        try
        {
            var registration = Task.Run(() => registry.RegisterPlugin("p.race", assembly, services, resources), cancellationToken);
            await Assert.That(entered.Wait(TimeSpan.FromSeconds(10), cancellationToken)).IsTrue()
                .Because("the health check constructor must start");

            timeProvider.Advance(TimeSpan.FromSeconds(2));
            release.Set();
            await registration.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            for (var attempt = 0; attempt < 200 && ReadStaticInt(type, "Constructed") == 0; attempt++)
            {
                await Task.Delay(10, cancellationToken);
            }

            await Assert.That(ReadStaticInt(type, "Constructed")).IsEqualTo(1);
            var registered = 0;
            var disposed = 0;
            for (var attempt = 0; attempt < 500; attempt++)
            {
                registered = registry.Snapshot("p.race").Count;
                disposed = ReadStaticInt(type, "DisposeCount");
                if (registered + disposed == 1)
                {
                    break;
                }

                await Task.Delay(10, cancellationToken);
            }

            await Assert.That(registered + disposed).IsEqualTo(1)
                .Because($"the late instance must be either registered or released exactly once, registered={registered} disposed={disposed}");

            await resources.DisposeAllAsync(cancellationToken);
            await Assert.That(ReadStaticInt(type, "DisposeCount")).IsLessThanOrEqualTo(1);
        }
        finally
        {
            release.Set();
            context.Unload();
        }
    }

    /// <summary>
    /// 验证迟到实例的挂死释放按限时放弃
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_LateConstructorHangingDispose_ReleasesWithinTimeout(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System; using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class HangingLateHealthCheck : IHealthCheck, IDisposable
            {
                public static readonly ManualResetEventSlim Entered = new ManualResetEventSlim(false);
                public static readonly ManualResetEventSlim ConstructorGate = new ManualResetEventSlim(false);
                public static readonly ManualResetEventSlim DisposeEntered = new ManualResetEventSlim(false);
                public static readonly ManualResetEventSlim DisposeGate = new ManualResetEventSlim(false);
                public static int Constructed;
                public HangingLateHealthCheck() { Entered.Set(); ConstructorGate.Wait(System.TimeSpan.FromSeconds(10)); Interlocked.Exchange(ref Constructed, 1); }
                public void Dispose() { DisposeEntered.Set(); DisposeGate.Wait(System.TimeSpan.FromSeconds(10)); }
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) =>
                    Task.FromResult(HealthCheckResult.Healthy());
            } }
            """;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                StartupTimeout = TimeSpan.FromMilliseconds(120),
                ShutdownTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var registry = new FurionPluginHealthCheckRegistry(NullLogger<FurionPluginHealthCheckRegistry>.Instance, options, TimeProvider.System);
        using var services = new ServiceCollection().BuildServiceProvider();
        var resources = new FurionPluginResourceLedger(NullLogger.Instance, TimeSpan.FromSeconds(5), "p.hang", TimeProvider.System);
        var assembly = CompileToContext("Furion.Health.HangingDispose." + Guid.NewGuid().ToString("N"), source, out var context);
        var type = assembly.GetType("PluginHealth.HangingLateHealthCheck", throwOnError: true)!;
        var entered = (ManualResetEventSlim)type.GetField("Entered")!.GetValue(null)!;
        var constructorGate = (ManualResetEventSlim)type.GetField("ConstructorGate")!.GetValue(null)!;
        var disposeEntered = (ManualResetEventSlim)type.GetField("DisposeEntered")!.GetValue(null)!;
        var disposeGate = (ManualResetEventSlim)type.GetField("DisposeGate")!.GetValue(null)!;
        try
        {
            var registration = Task.Run(() => registry.RegisterPlugin("p.hang", assembly, services, resources), cancellationToken);
            await Assert.That(entered.Wait(TimeSpan.FromSeconds(10), cancellationToken)).IsTrue()
                .Because("the health check constructor must start");

            await registration.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            constructorGate.Set();

            await Assert.That(disposeEntered.Wait(TimeSpan.FromSeconds(10), cancellationToken)).IsTrue()
                .Because("the late instance must reach its disposal path");
            await Assert.That(registry.Snapshot("p.hang")).IsEmpty();
        }
        finally
        {
            constructorGate.Set();
            disposeGate.Set();
            context.Unload();
        }
    }

    /// <summary>
    /// 读取类型上的静态整数字段
    /// </summary>
    /// <param name="type">目标类型</param>
    /// <param name="fieldName">字段名</param>
    /// <returns>字段值</returns>
    private static int ReadStaticInt(Type type, string fieldName) =>
        (int)type.GetField(fieldName, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>
    /// 只返回健康结果的检查项测试替身
    /// </summary>
    private sealed class StubHealthCheck : IHealthCheck
    {
        /// <inheritdoc />
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(HealthCheckResult.Healthy());
    }

    /// <summary>
    /// 读取迟到检查项的释放次数
    /// </summary>
    /// <param name="type">检查项类型</param>
    /// <returns>释放次数</returns>
    private static int ReadLateDisposeCount(Type type) =>
        (int)type.GetField("DisposeCount", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>
    /// 验证摘除检查项后装载上下文可被回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_Remove_ReleasesLoadContext(CancellationToken cancellationToken)
    {
        var registry = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        var weak = await RegisterAndRemove(registry, services);

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (weak.IsAlive && DateTime.UtcNow < deadline)
        {
            TestHelpers.WaitForCollection(weak);
            if (weak.IsAlive)
            {
                await Task.Delay(200, cancellationToken);
            }
        }

        await Assert.That(weak.IsAlive).IsFalse();
    }

    /// <summary>
    /// 验证进程内插件报告含内核检查与自检且聚合健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_InProcessHealthy_IncludesKernelAndPluginChecksAsync(CancellationToken cancellationToken)
    {
        var (executor, registry, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"), watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.healthy"));
        var evaluationResults = new List<string>();
        using var metricListener = TestHelpers.AttachCounterListener("furion.plugin.health_check.evaluations", [], evaluationResults, "result");

        var report = await executor.EvaluateOneAsync("p.healthy", cancellationToken);

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(report.Report.Entries.Count(entry => entry.Key == "kernel-watchdog")).IsEqualTo(1);
        var kernelEntry = report.Report.Entries.Single(entry => entry.Key == "kernel-watchdog").Value;
        await Assert.That(kernelEntry.Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(report.Report.Entries["kernel-watchdog"].Tags).Contains(tag => tag == FurionPluginHealthReport.KernelTag);
        await Assert.That(report.Report.Entries["p.healthy/Self"].Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(report.Report.Entries["p.healthy/Self"].Tags).DoesNotContain(FurionPluginHealthReport.KernelTag);
        await Assert.That(evaluationResults.ToArray()).Contains("healthy");
    }

    /// <summary>
    /// 验证单个检查项降级时插件聚合为降级
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_DegradedCheck_AggregatesDegradedAsync(CancellationToken cancellationToken)
    {
        var (executor, registry, _, _) = BuildExecutor("""
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class SlowHealthCheck : IHealthCheck
            { public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) => Task.FromResult(HealthCheckResult.Degraded("slow")); } }
            """);
        registry.Records.Add(InProcessRecord("p.degraded"));

        var report = await executor.EvaluateOneAsync("p.degraded", cancellationToken);

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Degraded);
    }

    /// <summary>
    /// 验证单个检查项抛异常只令这一项不健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_ThrowingCheck_IsolatesAndKeepsOthersAsync(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System; using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth
            {
                public sealed class GoodHealthCheck : IHealthCheck
                {
                    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) => Task.FromResult(HealthCheckResult.Healthy());
                }
                public sealed class BadHealthCheck : IHealthCheck
                {
                    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) => throw new InvalidOperationException("boom");
                }
            }
            """;
        var (executor, registry, _, _) = BuildExecutor(source, watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.mix"));

        var report = await executor.EvaluateOneAsync("p.mix", cancellationToken);

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(report.Report.Entries).Count().IsEqualTo(3);
        var bad = report.Report.Entries["p.mix/Bad"];
        await Assert.That(bad.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(bad.Description).Contains("boom");
        await Assert.That(report.Report.Entries["p.mix/Good"].Status).IsEqualTo(HealthStatus.Healthy);
    }

    /// <summary>
    /// 验证检查项不返回时按超时记为不健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_HangingCheck_TimesOutWithoutHangingAsync(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class HangHealthCheck : IHealthCheck
            {
                public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t)
                {
                    await Task.Delay(System.TimeSpan.FromSeconds(5));
                    return HealthCheckResult.Healthy();
                }
            } }
            """;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                HealthCheckTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var (executor, registry, _, _) = BuildExecutor(source, options: options, watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.hang"));
        var timeoutValues = new List<int>();
        using var timeoutListener = TestHelpers.AttachCounterListener("furion.plugin.health_check.timeouts", timeoutValues);
        var evaluationResults = new List<string>();
        using var evaluationListener = TestHelpers.AttachCounterListener("furion.plugin.health_check.evaluations", [], evaluationResults, "result");

        var report = await (executor.EvaluateOneAsync("p.hang", cancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(5), cancellationToken));

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
        var hung = report.Report.Entries["p.hang/Hang"];
        await Assert.That(hung.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(hung.Description).Contains("timed out");
        await Assert.That(report.Report.Entries["kernel-watchdog"].Status).IsEqualTo(HealthStatus.Healthy);
        await Assert.That(timeoutValues.ToArray()).Contains(1);
        await Assert.That(evaluationResults.ToArray()).Contains("unhealthy");
    }

    /// <summary>
    /// 验证自检在首个 await 前同步阻塞时按超时判不健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_SynchronousHangingCheck_TimesOutWithoutHangingAsync(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class SyncHangHealthCheck : IHealthCheck
            {
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t)
                {
                    Thread.Sleep(5_000);
                    return Task.FromResult(HealthCheckResult.Healthy());
                }
            } }
            """;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                HealthCheckTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var (executor, registry, _, _) = BuildExecutor(source, options: options, watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.synchang"));
        var timeoutValues = new List<int>();
        using var timeoutListener = TestHelpers.AttachCounterListener("furion.plugin.health_check.timeouts", timeoutValues);

        var report = await (executor.EvaluateOneAsync("p.synchang", cancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(5), cancellationToken));

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(report.Report.Entries.Count(entry => entry.Key.EndsWith("SyncHang", StringComparison.Ordinal))).IsEqualTo(1);
        var hung = report.Report.Entries.Single(entry => entry.Key.EndsWith("SyncHang", StringComparison.Ordinal)).Value;
        await Assert.That(hung.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(hung.Description).Contains("timed out");
        await Assert.That(timeoutValues.ToArray()).Contains(1);
    }

    /// <summary>
    /// 验证自检未结束时后续求值跳过，被放弃的检查结束后恢复
    /// </summary>
    /// <remarks>
    /// 未结束的自检不释放自检求值门。
    /// 跳过时返回不健康说明，不排队等待。
    /// 被放弃的检查计入按插件在途放弃计数，真正结束后递减。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_TimedOutCheck_NextRoundSkipsInFlightAndRecoversAfterSettleAsync(CancellationToken cancellationToken)
    {
        const string pluginId = "p.inflight";
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class StuckHealthCheck : IHealthCheck
            {
                public static readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public static readonly TaskCompletionSource Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public static int Calls;
                public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t)
                {
                    Interlocked.Increment(ref Calls);
                    Entered.TrySetResult();
                    await Gate.Task;
                    return HealthCheckResult.Healthy();
                }
            } }
            """;
        var (executor, checks, context) = BuildSinglePluginExecutor(pluginId, source,
            TimeSpan.FromMilliseconds(150));
        try
        {
            var type = (await Assert.That(checks.Snapshot(pluginId)).HasSingleItem())!.Check.GetType();
            var entered = (TaskCompletionSource)type.GetField("Entered")!.GetValue(null)!;
            var gate = (TaskCompletionSource)type.GetField("Gate")!.GetValue(null)!;

            var first = await executor.EvaluateOneAsync(pluginId, cancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            await Assert.That(entered.Task.IsCompleted).IsTrue();
            await Assert.That(first).IsNotNull();
            await Assert.That(first.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
            await Assert.That(ReadStaticInt(type, "Calls")).IsEqualTo(1);
            await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId)).IsEqualTo(1)
                .Because("The abandoned check must be counted per plugin while it is still in flight.");

            var second = await executor.EvaluateOneAsync(pluginId, cancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            await Assert.That(second).IsNotNull();
            await Assert.That(second.Report.Status).IsEqualTo(HealthStatus.Degraded);
            await Assert.That(ReadStaticInt(type, "Calls")).IsEqualTo(1)
                .Because("While the previous check is still in flight the next round must skip instead of starting another hung check.");
            var skipped = second.Report.Entries
                .Single(entry => entry.Key.EndsWith("Stuck", StringComparison.Ordinal)).Value;
            await Assert.That(skipped.Description).Contains("still running");
            await Assert.That(skipped.Data).IsNotNull();
            await Assert.That((bool)skipped.Data!["skipped"]!).IsTrue();

            gate.TrySetResult();
            await Assert.That(SpinWait.SpinUntil(() => FurionAbandonedInvocationCensus.Count(pluginId) == 0,
                    TimeSpan.FromSeconds(5))).IsTrue()
                .Because("The census must be decremented once the abandoned check really ends.");

            FurionPluginHealthReport? recovered = null;
            for (var attempt = 0; attempt < 100 && recovered?.Report.Status != HealthStatus.Healthy; attempt++)
            {
                await Task.Delay(20, cancellationToken);
                recovered = await executor.EvaluateOneAsync(pluginId, cancellationToken);
            }

            await Assert.That(recovered).IsNotNull();
            await Assert.That(recovered!.Report.Status).IsEqualTo(HealthStatus.Healthy);
            await Assert.That(ReadStaticInt(type, "Calls")).IsEqualTo(2)
                .Because("Once the abandoned check settles the in-flight gate must be released so checks run again.");
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
            FurionAbandonedInvocationCensus.Clear(pluginId);
            context.Unload();
        }
    }

    /// <summary>
    /// 验证健康检查超时放弃只递减一次在途放弃计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_AbandonedCheck_DecrementsCensusOnceAsync(CancellationToken cancellationToken)
    {
        const string pluginId = "p.census-once";
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class WaitHealthCheck : IHealthCheck
            {
                public static readonly TaskCompletionSource Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t)
                {
                    await Gate.Task;
                    return HealthCheckResult.Healthy();
                }
            } }
            """;
        var (executor, checks, context) = BuildSinglePluginExecutor(pluginId, source, TimeSpan.FromMilliseconds(150));
        var handlerGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var type = (await Assert.That(checks.Snapshot(pluginId)).HasSingleItem())!.Check.GetType();
            var healthGate = (TaskCompletionSource)type.GetField("Gate")!.GetValue(null)!;

            var handlerOutcome = await FurionPluginWatchdog.RunEventHandlerAsync(
                _ => handlerGate.Task,
                TimeSpan.FromMilliseconds(100),
                pluginId,
                new object(),
                NullLogger.Instance,
                TimeProvider.System);
            await Assert.That(handlerOutcome).IsEqualTo(FurionEventHandlerOutcome.TimedOut);
            await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId)).IsEqualTo(1);

            _ = await executor.EvaluateOneAsync(pluginId, cancellationToken);
            await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId)).IsEqualTo(2);

            healthGate.TrySetResult();
            await Assert.That(SpinWait.SpinUntil(() => FurionAbandonedInvocationCensus.Count(pluginId) == 1,
                TimeSpan.FromSeconds(5))).IsTrue();

            handlerGate.TrySetResult();
            await Assert.That(SpinWait.SpinUntil(() => FurionAbandonedInvocationCensus.Count(pluginId) == 0,
                TimeSpan.FromSeconds(5))).IsTrue();
        }
        finally
        {
            handlerGate.TrySetResult();
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
            FurionAbandonedInvocationCensus.Clear(pluginId);
            context.Unload();
        }
    }

    /// <summary>
    /// 验证插件隔离时健康检查返回不健康说明
    /// </summary>
    /// <remarks>
    /// 隔离后不启动新的健康检查。
    /// 内核检查与插件自检都说明处于隔离。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_QuarantinedPlugin_SkipsChecksAndReportsUnhealthyAsync(CancellationToken cancellationToken)
    {
        const string pluginId = "p.quarantined";
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class CountingHealthCheck : IHealthCheck
            {
                public static int Calls;
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t)
                {
                    Interlocked.Increment(ref Calls);
                    return Task.FromResult(HealthCheckResult.Healthy());
                }
            } }
            """;
        var (executor, checks, context) = BuildSinglePluginExecutor(pluginId, source, TimeSpan.FromSeconds(5));
        try
        {
            var type = (await Assert.That(checks.Snapshot(pluginId)).HasSingleItem())!.Check.GetType();
            FurionInvocationTimeoutQuarantine.Quarantine(pluginId);

            var report = await executor.EvaluateOneAsync(pluginId, cancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            await Assert.That(report).IsNotNull();
            await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
            await Assert.That(ReadStaticInt(type, "Calls")).IsEqualTo(0)
                .Because("A quarantined plugin must not start new health checks.");
            var kernel = report.Report.Entries["kernel-watchdog"];
            await Assert.That(kernel.Status).IsEqualTo(HealthStatus.Unhealthy);
            await Assert.That(kernel.Description).Contains("quarantined");
            var skipped = report.Report.Entries
                .Single(entry => entry.Key.EndsWith("Counting", StringComparison.Ordinal)).Value;
            await Assert.That(skipped.Status).IsEqualTo(HealthStatus.Unhealthy);
            await Assert.That(skipped.Description).Contains("quarantined");
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
            FurionAbandonedInvocationCensus.Clear(pluginId);
            context.Unload();
        }
    }

    /// <summary>
    /// 验证存在超过看门狗死线的在途守卫时内核检查为不健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_OverdueWatchdog_KernelUnhealthyAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var watchdog = new FakeWatchdogStore
        {
            Guards = [new FurionWatchdogGuardRecord("p.stuck", "invocation", "scope", now.AddMinutes(-2), now.AddMinutes(-1))]
        };
        var (executor, registry, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"), watchdog: watchdog);
        registry.Records.Add(InProcessRecord("p.stuck"));

        var report = await executor.EvaluateOneAsync("p.stuck", cancellationToken);

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(report.Report.Entries["kernel-watchdog"].Status).IsEqualTo(HealthStatus.Unhealthy);
    }

    /// <summary>
    /// 验证进程型插件外部进程未运行时内核检查为不健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_ProcessNotRunning_KernelUnhealthyAsync(CancellationToken cancellationToken)
    {
        var environment = new TestHostEnvironment();
        var processHost = new FurionExternalProcessHost(environment, new FurionOptions(), NullLoggerFactory.Instance, NullLogger<FurionExternalProcessHost>.Instance, runtimeObservation: new FurionProcessRuntimeObservation(new FurionProcessIoProbe()));
        var (executor, registry, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"), processHost: processHost);
        registry.Records.Add(ProcessRecord("p.process"));

        var report = await executor.EvaluateOneAsync("p.process", cancellationToken);

        await Assert.That(report).IsNotNull();
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(report.Report.Entries["kernel-process"].Status).IsEqualTo(HealthStatus.Unhealthy);
    }

    /// <summary>
    /// 验证插件未运行时实时查询返回空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evaluate_NotRunning_ReturnsNullAsync(CancellationToken cancellationToken)
    {
        var (executor, registry, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"));
        registry.Records.Add(InProcessRecord("p.off", FurionPluginState.Disabled));

        var report = await executor.EvaluateOneAsync("p.off", cancellationToken);

        await Assert.That(report).IsNull();
    }

    /// <summary>
    /// 验证聚合评估超过总预算时有界返回并说明降级原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EvaluateAll_ExceedsAggregateBudget_ReturnsBoundedAndExplained(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { HealthCheckTimeout = TimeSpan.FromSeconds(30) }
        };
        var (executor, registry, _, _) = BuildExecutor(
            HangCheckSource,
            options,
            watchdog: new FakeWatchdogStore(),
            aggregateBudget: TimeSpan.FromMilliseconds(150));
        registry.Records.Add(InProcessRecord("p.hang"));
        var stopwatch = Stopwatch.StartNew();

        var reports = await executor.EvaluateAllAsync(cancellationToken);

        var elapsed = stopwatch.ElapsedMilliseconds;
        var report = (await Assert.That(reports).HasSingleItem())!;
        await Assert.That(elapsed).IsLessThan(5000);
        await Assert.That(report.Report.Status).IsEqualTo(HealthStatus.Degraded);
        await Assert.That(report.Report.Entries.ContainsKey(FurionPluginHealthCheckExecutor.BudgetEntryName)).IsTrue();
        await Assert.That(report.Report.Entries[FurionPluginHealthCheckExecutor.BudgetEntryName].Description).Contains("aggregate budget");
    }

    /// <summary>
    /// 验证全量评估只包含运行中插件并按插件标识排序
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EvaluateAll_OnlyActive_AndSortedAsync(CancellationToken cancellationToken)
    {
        var (executor, registry, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"), watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.b"));
        registry.Records.Add(InProcessRecord("p.a"));
        registry.Records.Add(InProcessRecord("p.disabled", FurionPluginState.Disabled));

        var reports = await executor.EvaluateAllAsync(cancellationToken);

        await Assert.That([.. reports.Select(static report => report.PluginId)]).IsEquivalentTo(["p.a", "p.b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证只在运行面出现的开发模式插件也纳入健康评估
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EvaluateAll_IncludesDeveloperPathsAsync(CancellationToken cancellationToken)
    {
        var (executor, registry, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"), watchdog: new FakeWatchdogStore());
        registry.ExtraRunning.Add(InProcessRecord("p.dev"));

        var reports = await executor.EvaluateAllAsync(cancellationToken);

        await Assert.That(reports).Contains(static report => report.PluginId == "p.dev");
        await Assert.That(registry.Installed).DoesNotContain(static record => record.PluginId == "p.dev");
    }

    /// <summary>
    /// 验证无运行插件时原生聚合检查为健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Aggregate_NoPlugins_HealthyAsync(CancellationToken cancellationToken)
    {
        var (executor, _, _, _) = BuildExecutor(CheckSource("SelfHealthCheck"));
        var aggregate = new FurionPluginsHealthCheck(executor);

        var result = await aggregate.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        await Assert.That(result.Status).IsEqualTo(HealthStatus.Healthy);
    }

    /// <summary>
    /// 验证原生聚合检查取最差状态且数据不含插件标识
    /// </summary>
    /// <remarks>
    /// 聚合检查通常挂在匿名可访问的 /health 上，数据里带插件标识等于对外公开插件清单。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Aggregate_UnhealthyPlugin_WorstStatusAndCountsOnlyAsync(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class DownHealthCheck : IHealthCheck
            { public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t) => Task.FromResult(HealthCheckResult.Unhealthy("down")); } }
            """;
        var (executor, registry, _, _) = BuildExecutor(source, watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.down"));
        var aggregate = new FurionPluginsHealthCheck(executor);

        var result = await aggregate.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        await Assert.That(result.Status).IsEqualTo(HealthStatus.Unhealthy);
        await Assert.That(result.Data).IsNotNull();
        await Assert.That(result.Data!["unhealthy"]).IsEqualTo(1);
        await Assert.That(result.Data["total"]).IsEqualTo(1);
        await Assert.That(result.Data.Keys).DoesNotContain("p.down");
        await Assert.That(result.Description).Contains("1 unhealthy");
    }

    /// <summary>
    /// 注册后摘除并返回装载上下文弱引用，供回收断言
    /// </summary>
    /// <param name="registry">健康检查注册表</param>
    /// <param name="services">服务提供器</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RegisterAndRemove(FurionPluginHealthCheckRegistry registry, IServiceProvider services)
    {
        var assembly = CompileToContext("Furion.Health.Residue." + Guid.NewGuid().ToString("N"), CheckSource("SelfHealthCheck"), out var context);
        registry.RegisterPlugin("p.residue", assembly, services, resources: null);
        await Assert.That(registry.Snapshot("p.residue")).IsNotEmpty();
        registry.RemovePlugin("p.residue");
        await Assert.That(registry.Snapshot("p.residue")).IsEmpty();
        return new WeakReference(context);
    }

    /// <summary>
    /// 验证并发巡检占用自检求值门时聚合端点保持健康
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentMonitorRound_AggregateEndpointStaysHealthy(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading;
            using System.Threading.Tasks;
            namespace PluginHealth { public sealed class BlockingHealthCheck : IHealthCheck
            {
                public static readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public static readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token)
                {
                    Entered.TrySetResult();
                    await Release.Task.WaitAsync(token);
                    return HealthCheckResult.Healthy();
                }
            } }
            """;
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { HealthCheckTimeout = TimeSpan.FromMilliseconds(150) }
        };
        var clock = new FakeTimeProvider();
        var (executor, registry, _, checks) = BuildExecutor(source, options: options, watchdog: new FakeWatchdogStore(), timeProvider: clock);
        registry.Records.Add(InProcessRecord("p.hang"));
        var checkType = (await Assert.That(checks.Snapshot("p.hang")).HasSingleItem())!.Check.GetType();
        var entered = (TaskCompletionSource)checkType.GetField("Entered")!.GetValue(null)!;
        var release = (TaskCompletionSource)checkType.GetField("Release")!.GetValue(null)!;
        var monitor = executor.EvaluateOneAsync("p.hang", cancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        var aggregate = new FurionPluginsHealthCheck(executor);
        var result = await aggregate.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        await Assert.That(result.Status).IsEqualTo(HealthStatus.Healthy);
        release.TrySetResult();
        await monitor.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    /// <summary>
    /// 构造执行器并登记一个插件的自检
    /// </summary>
    /// <param name="checkSource">插件检查项源码</param>
    /// <param name="options">大脑配置，为空时用默认配置，默认空</param>
    /// <param name="watchdog">看门狗观测存储，为空时跳过内核看门狗检查，默认空</param>
    /// <param name="processHost">外部进程宿主，为空时跳过进程存活检查，默认空</param>
    /// <param name="aggregateBudget">聚合评估总预算，为空时用默认值，默认空</param>
    /// <param name="timeProvider">时钟，为空时使用系统时钟，默认空</param>
    /// <returns>执行器、假注册中心、配置与健康检查注册表</returns>
    private static (FurionPluginHealthCheckExecutor Executor, ConfigurableRegistry Registry, FurionOptions Options, FurionPluginHealthCheckRegistry Checks) BuildExecutor(
        string checkSource,
        FurionOptions? options = null,
        FakeWatchdogStore? watchdog = null,
        FurionExternalProcessHost? processHost = null,
        TimeSpan? aggregateBudget = null,
        TimeProvider? timeProvider = null)
    {
        var activeOptions = options ?? new FurionOptions();
        var pluginRegistry = new ConfigurableRegistry();
        var checks = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        var assembly = CompileToContext("Furion.Health.Plugin." + Guid.NewGuid().ToString("N"), checkSource, out _);
        checks.RegisterPlugin("p.healthy", assembly, services, resources: null);
        checks.RegisterPlugin("p.degraded", assembly, services, resources: null);
        checks.RegisterPlugin("p.mix", assembly, services, resources: null);
        checks.RegisterPlugin("p.hang", assembly, services, resources: null);
        checks.RegisterPlugin("p.stuck", assembly, services, resources: null);
        checks.RegisterPlugin("p.down", assembly, services, resources: null);
        checks.RegisterPlugin("p.synchang", assembly, services, resources: null);
        var executor = new FurionPluginHealthCheckExecutor(pluginRegistry, checks, activeOptions, timeProvider ?? TimeProvider.System, NullLogger<FurionPluginHealthCheckExecutor>.Instance, processHost, watchdog, aggregateBudget);
        return (executor, pluginRegistry, activeOptions, checks);
    }

    /// <summary>
    /// 构造只登记一个插件自检的执行器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="checkSource">插件检查项源码</param>
    /// <param name="timeout">单个检查项限时</param>
    /// <returns>执行器、健康检查注册表与可回收装载上下文</returns>
    private static (FurionPluginHealthCheckExecutor Executor, FurionPluginHealthCheckRegistry Checks, TestLoadContext Context) BuildSinglePluginExecutor(string pluginId, string checkSource, TimeSpan timeout)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { HealthCheckTimeout = timeout }
        };
        var pluginRegistry = new ConfigurableRegistry();
        var checks = new FurionPluginHealthCheckRegistry();
        using var services = new ServiceCollection().BuildServiceProvider();
        var assembly = CompileToContext("Furion.Health.Single." + Guid.NewGuid().ToString("N"), checkSource, out var context);
        checks.RegisterPlugin(pluginId, assembly, services, resources: null);
        pluginRegistry.Records.Add(InProcessRecord(pluginId));
        var executor = new FurionPluginHealthCheckExecutor(pluginRegistry, checks, options, TimeProvider.System,
            NullLogger<FurionPluginHealthCheckExecutor>.Instance);
        return (executor, checks, context);
    }

    /// <summary>
    /// 验证同一检查实例不会被并发求值同时进入
    /// </summary>
    /// <remarks>
    /// 插件作者不会预期检查项线程安全。
    /// 同一插件的求值必须串行。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentEvaluations_DoNotOverlapOnSameCheck(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading; using System.Threading.Tasks;
            namespace PluginHealth { public sealed class OverlapHealthCheck : IHealthCheck
            {
                public static int Active;
                public static int Overlaps;
                public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext c, CancellationToken t)
                {
                    if (Interlocked.Increment(ref Active) > 1) { Interlocked.Exchange(ref Overlaps, 1); }
                    try { await Task.Delay(100, t); } finally { Interlocked.Decrement(ref Active); }
                    return HealthCheckResult.Healthy();
                }
            } }
            """;
        var (executor, registry, _, checks) = BuildExecutor(source, watchdog: new FakeWatchdogStore());
        registry.Records.Add(InProcessRecord("p.healthy"));

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => executor.EvaluateOneAsync("p.healthy", cancellationToken)))
            .WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        var type = (await Assert.That(checks.Snapshot("p.healthy")).HasSingleItem())!.Check.GetType();
        await Assert.That((int)type.GetField("Overlaps")!.GetValue(null)!).IsEqualTo(0)
            .Because("Concurrent health evaluations must not enter the same check instance simultaneously.");
    }

    /// <summary>
    /// 验证求值在飞时移除插件不抛 <see cref="ObjectDisposedException" />
    /// </summary>
    /// <remarks>
    /// 卸载会同时移除执行器信号量与注册表条目。
    /// 在飞检查仍持有旧实例，移除不能释放它。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RemovePlugin_WhileEvaluationInFlight_DoesNotThrowObjectDisposed(CancellationToken cancellationToken)
    {
        const string source = """
            using Microsoft.Extensions.Diagnostics.HealthChecks;
            using System.Threading;
            using System.Threading.Tasks;
            namespace PluginHealth { public sealed class BlockingHealthCheck : IHealthCheck
            {
                public static readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public static readonly TaskCompletionSource Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token)
                {
                    Entered.TrySetResult();
                    await Gate.Task.WaitAsync(token);
                    return HealthCheckResult.Healthy();
                }
            } }
            """;
        var (executor, registry, _, checks) = BuildExecutor(source);
        registry.Records.Add(InProcessRecord("p.healthy"));

        var evaluation = executor.EvaluateOneAsync("p.healthy", cancellationToken);
        var entry = (await Assert.That(checks.Snapshot("p.healthy")).HasSingleItem())!;
        var type = entry.Check.GetType();
        var entered = (TaskCompletionSource)type.GetField("Entered")!.GetValue(null)!;
        var gate = (TaskCompletionSource)type.GetField("Gate")!.GetValue(null)!;
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        executor.RemovePlugin("p.healthy");
        checks.RemovePlugin("p.healthy");
        gate.TrySetResult();

        var report = await evaluation.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(report).IsNotNull();
        await Assert.That(report!.Report.Status).IsEqualTo(HealthStatus.Healthy);
    }

    /// <summary>
    /// 构造只含单个健康检查项的插件源码
    /// </summary>
    /// <param name="typeName">检查项类型名，需以 HealthCheck 结尾</param>
    /// <returns>插件源码</returns>
    private static string CheckSource(string typeName) => $$"""
        using Microsoft.Extensions.Diagnostics.HealthChecks;
        using System.Threading;
        using System.Threading.Tasks;
        namespace PluginHealth
        {
            public sealed class {{typeName}} : IHealthCheck
            {
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                    Task.FromResult(HealthCheckResult.Healthy("ok"));
            }
        }
        """;

    /// <summary>
    /// 永不及时返回的健康检查项源码
    /// </summary>
    private const string HangCheckSource = """
        using Microsoft.Extensions.Diagnostics.HealthChecks;
        using System.Threading;
        using System.Threading.Tasks;
        namespace PluginHealth
        {
            public sealed class HangCheck : IHealthCheck
            {
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                    Task.Delay(System.TimeSpan.FromSeconds(30)).ContinueWith(static _ => HealthCheckResult.Healthy("late"));
            }
        }
        """;

    /// <summary>
    /// 带释放计数的可释放健康检查项源码
    /// </summary>
    private const string DisposableCheckSource = """
        using Microsoft.Extensions.Diagnostics.HealthChecks;
        using System.Threading;
        using System.Threading.Tasks;
        namespace PluginHealth
        {
            public sealed class TrackedHealthCheck : IHealthCheck, System.IDisposable
            {
                public static int DisposeCount;
                public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                    Task.FromResult(HealthCheckResult.Healthy());
                public void Dispose()
                {
                    System.Threading.Interlocked.Increment(ref DisposeCount);
                }
            }
        }
        """;

    /// <summary>
    /// 读取可释放检查项的释放次数
    /// </summary>
    /// <param name="assembly">插件程序集</param>
    /// <returns>释放次数</returns>
    private static int ReadDisposeCount(Assembly assembly)
    {
        var type = assembly.GetType("PluginHealth.TrackedHealthCheck", throwOnError: true)!;
        return (int)type.GetField("DisposeCount", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
    }

    /// <summary>
    /// 构造进程内插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="state">插件状态，默认已启用</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord InProcessRecord(string pluginId, FurionPluginState state = FurionPluginState.Enabled) => new()
    {
        PluginId = pluginId,
        Manifest = TestHelpers.Manifest(pluginId),
        State = state,
        InstallPath = "path",
        InstalledAtUtc = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 构造进程型插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord ProcessRecord(string pluginId) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Shape = FurionPluginShape.Process,
            Process = new FurionPluginProcess { Command = ["missing-executable"] }
        },
        State = FurionPluginState.Enabled,
        InstallPath = "path",
        InstalledAtUtc = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 把源码编译并加载到独立的可回收装载上下文
    /// </summary>
    /// <param name="assemblyName">程序集名</param>
    /// <param name="source">插件源码</param>
    /// <param name="context">输出的可回收装载上下文</param>
    /// <returns>插件程序集</returns>
    private static Assembly CompileToContext(string assemblyName, string source, out TestLoadContext context)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));
        var references = FurionTestPluginCompiler.BuildReferences();
        var compilation = CSharpCompilation.Create(
            assemblyName,
            [syntaxTree],
            references.Values,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, nullableContextOptions: NullableContextOptions.Enable));

        using var pe = new MemoryStream();
        var result = compilation.Emit(pe);
        Fail.Unless(result.Success, "the test compilation did not succeed");

        context = new TestLoadContext(assemblyName);
        return context.LoadFromStream(new MemoryStream(pe.ToArray()));
    }

    /// <summary>
    /// 测试用插件注册中心替身
    /// </summary>
    /// <remarks>
    /// 替换真实注册中心，已安装记录与额外运行记录由测试喂入。
    /// 激活判定可自定义，写方法不实现。
    /// </remarks>
    private sealed class ConfigurableRegistry : IFurionPluginRegistry
    {
        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <summary>
        /// 已安装记录
        /// </summary>
        public List<FurionPluginRecord> Records { get; } = [];

        /// <summary>
        /// 激活判定委托
        /// </summary>
        public Func<string, bool> Active { get; set; } = static _ => true;

        /// <summary>
        /// 仅在运行面出现的额外记录，模拟开发模式插件
        /// </summary>
        public List<FurionPluginRecord> ExtraRunning { get; } = [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => Records;

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Running => [.. Records, .. ExtraRunning];

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => Records.Exists(record => record.PluginId == pluginId);

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => Records.FirstOrDefault(record => record.PluginId == pluginId);

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public bool IsActive(string pluginId) => Active(pluginId);

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        IReadOnlyList<FurionPluginCleanupDeadLetter> IFurionPluginQuery.AbandonedCleanups => throw new NotSupportedException("The test registry does not expose cleanup dead letters.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetPublicPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose public prefixes.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetFrontendPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose frontend prefixes.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.UpgradeAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support upgrades.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.ReloadAsync(string pluginId, FurionReloadOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support reloads.");

        /// <inheritdoc />
        Task IFurionPluginLifecycleOperations.ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support license provisioning.");
    }

    /// <summary>
    /// 测试用看门狗观测存储替身
    /// </summary>
    /// <remarks>
    /// 只让查询守卫返回预设清单，其余方法不做处理。
    /// 守卫超时未释放时内核健康检查判为不健康。
    /// </remarks>
    private sealed class FakeWatchdogStore : IFurionWatchdogMonitorStore
    {
        /// <summary>
        /// 返回的执行中守卫
        /// </summary>
        public IReadOnlyList<FurionWatchdogGuardRecord> Guards { get; set; } = [];

        /// <inheritdoc />
        public void RecordTimeout(FurionWatchdogTimeoutRecord record)
        {
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionWatchdogTimeoutRecord> QueryTimeouts(FurionWatchdogTimeoutQuery query) => [];

        /// <inheritdoc />
        public int CountTimeouts() => 0;

        /// <inheritdoc />
        public string? RegisterGuard(FurionWatchdogGuardRecord guard) => null;

        /// <inheritdoc />
        public void CompleteGuard(string? guardToken)
        {
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionWatchdogGuardRecord> GetGuards(string? pluginId) => Guards;

        /// <inheritdoc />
        public void Remove(string pluginId)
        {
        }
    }

    /// <summary>
    /// 测试用宿主环境替身
    /// </summary>
    /// <remarks>
    /// 返回固定应用名、环境名 Testing 与临时目录内容根。
    /// </remarks>
    private sealed class TestHostEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Health.Tests";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "furion-health-tests-" + Guid.NewGuid().ToString("N"));

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Testing";
    }

    /// <summary>
    /// 验证未登记检查项的释放不阻塞登记调用方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeUnregisteredCheck_DoesNotBlockCaller(CancellationToken cancellationToken)
    {
        var registry = new FurionPluginHealthCheckRegistry(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { ShutdownTimeout = TimeSpan.FromSeconds(10) }
        });
        var check = new SlowDisposeHealthCheck();
        var method = typeof(FurionPluginHealthCheckRegistry).GetMethod("DisposeUnregisteredCheck", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var started = Stopwatch.GetTimestamp();
        _ = method.Invoke(registry, [check, "slow-dispose-plugin"]);
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(elapsed < TimeSpan.FromSeconds(1)).IsTrue()
            .Because($"disposing an unregistered health check must not block the caller, but took {elapsed}.");
        await check.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    /// <summary>
    /// 释放会短暂阻塞的健康检查项
    /// </summary>
    private sealed class SlowDisposeHealthCheck : IHealthCheck, IDisposable
    {
        /// <summary>
        /// 释放完成信号
        /// </summary>
        public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(HealthCheckResult.Healthy());

        /// <inheritdoc />
        public void Dispose()
        {
            Thread.Sleep(2000); // furion-wait-discipline-ignore: 模拟挂死释放的下界等待 | 为何有界: 固定 2 秒后必放行，测试用超时兜底
            Disposed.TrySetResult();
        }
    }

    /// <summary>
    /// 测试用可回收程序集加载上下文
    /// </summary>
    /// <remarks>
    /// 卸载时整个上下文连同程序集一起释放内存。
    /// 测试结束必须调用 Unload。
    /// </remarks>
    /// <param name="name">装载上下文名称</param>
    private sealed class TestLoadContext(string name) : AssemblyLoadContext(name, isCollectible: true)
    {
        /// <inheritdoc />
        protected override Assembly? Load(AssemblyName assemblyName) => null;

        /// <inheritdoc />
        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;
    }
}
