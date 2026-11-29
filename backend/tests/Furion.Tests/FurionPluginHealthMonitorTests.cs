// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.Registry;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 验证插件健康巡检、指标与管理门面的单元测试
/// </summary>
/// <remarks>
/// 覆盖首次观测建立基线、状态翻转发布事件与指标增减。
/// 插件消失时只清指标不发事件。
/// </remarks>
public sealed class FurionPluginHealthMonitorTests
{
    /// <summary>
    /// 验证首次观测只建立基线不发事件，状态翻转才发布变更事件，插件消失不发事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Scan_StatusChange_PublishesEvent_ThenRemovesSilentlyAsync(CancellationToken cancellationToken)
    {
        var harness = BuildHarness();
        var events = new ConcurrentBag<FurionPluginHealthChangedEvent>();
        using var subscription = harness.Bus.Subscribe<FurionPluginHealthChangedEvent>((changed, _) =>
        {
            events.Add(changed);
            return Task.CompletedTask;
        });
        harness.Registry.Records.Add(InProcessRecord("p"));
        try
        {
            await harness.Monitor.ScanAsync(cancellationToken);
            await Assert.That(events).IsEmpty();

            harness.Checks.RegisterPlugin("p", harness.UnhealthyAssembly, harness.Services, resources: null);
            await harness.Monitor.ScanAsync(cancellationToken);
            await WaitUntilAsync(() => events.Count >= 1);

            var changed = (await Assert.That(events).HasSingleItem())!;
            await Assert.That(changed.PluginId).IsEqualTo("p");
            await Assert.That(changed.Previous).IsEqualTo(HealthStatus.Healthy);
            await Assert.That(changed.Current).IsEqualTo(HealthStatus.Unhealthy);

            harness.Registry.Active = static _ => false;
            await harness.Monitor.ScanAsync(cancellationToken);
            await Assert.That(events).HasSingleItem();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证状态翻转与插件消失时按状态标签增减健康插件指标
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Scan_StatusChange_AdjustsGaugeByStatusAsync(CancellationToken cancellationToken)
    {
        var harness = BuildHarness();
        var measurements = new ConcurrentBag<(int Value, string Status)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && instrument.Name == "furion.plugin.health")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<int>((instrument, value, tags, state) =>
        {
            var status = string.Empty;
            foreach (var tag in tags)
            {
                if (tag.Key == "status")
                {
                    status = tag.Value?.ToString() ?? string.Empty;
                }
            }

            measurements.Add((value, status));
        });
        listener.Start();

        harness.Registry.Records.Add(InProcessRecord("p"));
        try
        {
            await harness.Monitor.ScanAsync(cancellationToken);
            harness.Checks.RegisterPlugin("p", harness.UnhealthyAssembly, harness.Services, resources: null);
            await harness.Monitor.ScanAsync(cancellationToken);
            harness.Registry.Active = static _ => false;
            await harness.Monitor.ScanAsync(cancellationToken);

            await Assert.That(measurements).Contains((1, "healthy"));
            await Assert.That(measurements).Contains((-1, "healthy"));
            await Assert.That(measurements).Contains((1, "unhealthy"));
            await Assert.That(measurements).Contains((-1, "unhealthy"));
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证未装配健康服务时门面返回空默认值
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Administration_WithoutHealth_ReturnsDefaultsAsync(CancellationToken cancellationToken)
    {
        var administration = new FurionPluginAdministration(new MonitorRegistry());

        var report = await administration.GetHealthAsync("p", cancellationToken);
        var all = await administration.CheckHealthAsync(cancellationToken);

        await Assert.That(report).IsNull();
        await Assert.That(all).IsEmpty();
    }

    /// <summary>
    /// 验证门面转发健康查询，运行插件返回报告，未运行插件返回空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Administration_WithHealth_ForwardsQueriesAsync(CancellationToken cancellationToken)
    {
        var registry = new MonitorRegistry();
        registry.Records.Add(InProcessRecord("p"));
        var checks = new FurionPluginHealthCheckRegistry();
        var services = new ServiceCollection().BuildServiceProvider();
        var assembly = CompileToContext("Furion.Health.Admin." + Guid.NewGuid().ToString("N"), HealthySource, out var context);
        checks.RegisterPlugin("p", assembly, services, resources: null);
        var executor = new FurionPluginHealthCheckExecutor(registry, checks, new FurionOptions(), TimeProvider.System, NullLogger<FurionPluginHealthCheckExecutor>.Instance);
        var administration = new FurionPluginAdministration(registry, new FurionPluginHealthQuery(executor));
        try
        {
            var report = await administration.GetHealthAsync("p", cancellationToken);
            await Assert.That(report).IsNotNull();
            await Assert.That(report!.PluginId).IsEqualTo("p");

            var missing = await administration.GetHealthAsync("absent", cancellationToken);
            await Assert.That(missing).IsNull();

            var all = await administration.CheckHealthAsync(cancellationToken);
            await Assert.That((await Assert.That(all).HasSingleItem())!.PluginId).IsEqualTo("p");
        }
        finally
        {
            checks.RemovePlugin("p");
            services.Dispose();
            context.Unload();
        }
    }

    /// <summary>
    /// 验证健康变化事件发布失败后下次巡检继续发布
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Scan_EventPublishFails_RetriesOnNextScanAsync(CancellationToken cancellationToken)
    {
        var bus = new FailingOnceEventBus();
        var harness = BuildHarness(bus);
        var failures = new List<int>();
        using var listener = TestHelpers.AttachCounterListener("furion.plugin.health.changed_publish_failures", failures);
        harness.Registry.Records.Add(InProcessRecord("p"));
        try
        {
            await harness.Monitor.ScanAsync(cancellationToken);
            harness.Checks.RegisterPlugin("p", harness.UnhealthyAssembly, harness.Services, resources: null);

            await harness.Monitor.ScanAsync(cancellationToken);
            await Assert.That(bus.Published).IsEmpty();
            await Assert.That(failures.ToArray()).Contains(1);

            await harness.Monitor.ScanAsync(cancellationToken);
            var changed = (await Assert.That(bus.Published).HasSingleItem())!;
            await Assert.That(changed.PluginId).IsEqualTo("p");
            await Assert.That(changed.Current).IsEqualTo(HealthStatus.Unhealthy);

            await harness.Monitor.ScanAsync(cancellationToken);
            await Assert.That(bus.Published).HasSingleItem();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 构造巡检测试夹具，含事件总线、巡检服务、注册中心、检查注册表与健康、不健康两套程序集
    /// </summary>
    /// <param name="eventBus">事件总线，为空时使用内置总线</param>
    /// <returns>巡检测试夹具</returns>
    private static Harness BuildHarness(IFurionEventBus? eventBus = null)
    {
        var registry = new MonitorRegistry();
        var checks = new FurionPluginHealthCheckRegistry();
        var services = new ServiceCollection().BuildServiceProvider();
        var healthyAssembly = CompileToContext("Furion.Health.Monitor.Good." + Guid.NewGuid().ToString("N"), HealthySource, out var healthyContext);
        var unhealthyAssembly = CompileToContext("Furion.Health.Monitor.Bad." + Guid.NewGuid().ToString("N"), UnhealthySource, out var unhealthyContext);
        checks.RegisterPlugin("p", healthyAssembly, services, resources: null);
        var executor = new FurionPluginHealthCheckExecutor(registry, checks, new FurionOptions(), TimeProvider.System, NullLogger<FurionPluginHealthCheckExecutor>.Instance);
        var bus = eventBus ?? new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var monitor = new FurionPluginHealthMonitorWorker(executor, new FurionOptions(), bus, TimeProvider.System, NullLogger<FurionPluginHealthMonitorWorker>.Instance);
        return new Harness(bus, monitor, registry, checks, services, healthyAssembly, unhealthyAssembly, healthyContext, unhealthyContext);
    }

    /// <summary>
    /// 限时等到条件成立
    /// </summary>
    /// <param name="condition">条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken = default)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (!condition() && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(20, cancellationToken);
        }
    }

    /// <summary>
    /// 构造进程内插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord InProcessRecord(string pluginId) => new()
    {
        PluginId = pluginId,
        Manifest = TestHelpers.Manifest(pluginId),
        State = FurionPluginState.Enabled,
        InstallPath = "path",
        InstalledAt = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 健康检查项源码
    /// </summary>
    private const string HealthySource = """
        using Microsoft.Extensions.Diagnostics.HealthChecks;
        using System.Threading;
        using System.Threading.Tasks;
        namespace PluginHealth { public sealed class SelfHealthCheck : IHealthCheck
        {
            public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                Task.FromResult(HealthCheckResult.Healthy());
        } }
        """;

    /// <summary>
    /// 不健康检查项源码
    /// </summary>
    private const string UnhealthySource = """
        using Microsoft.Extensions.Diagnostics.HealthChecks;
        using System.Threading;
        using System.Threading.Tasks;
        namespace PluginHealth { public sealed class SelfHealthCheck : IHealthCheck
        {
            public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token) =>
                Task.FromResult(HealthCheckResult.Unhealthy("down"));
        } }
        """;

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
    /// 健康巡检测试的整套夹具
    /// </summary>
    /// <remarks>
    /// 一次装配事件总线、巡检服务、假注册中心、检查注册表与健康、不健康两套程序集。
    /// 两套程序集各自挂在一个可回收装载上下文上，Dispose 时摘除插件、释放服务并卸载上下文。
    /// </remarks>
    /// <param name="Bus">事件总线</param>
    /// <param name="Monitor">健康巡检服务</param>
    /// <param name="Registry">可控插件注册中心</param>
    /// <param name="Checks">健康检查注册表</param>
    /// <param name="Services">服务提供器</param>
    /// <param name="HealthyAssembly">健康检查程序集</param>
    /// <param name="UnhealthyAssembly">不健康检查程序集</param>
    /// <param name="HealthyContext">健康检查装载上下文</param>
    /// <param name="UnhealthyContext">不健康检查装载上下文</param>
    private sealed record Harness(
        IFurionEventBus Bus,
        FurionPluginHealthMonitorWorker Monitor,
        MonitorRegistry Registry,
        FurionPluginHealthCheckRegistry Checks,
        ServiceProvider Services,
        Assembly HealthyAssembly,
        Assembly UnhealthyAssembly,
        TestLoadContext HealthyContext,
        TestLoadContext UnhealthyContext) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            Checks.RemovePlugin("p");
            Services.Dispose();
            HealthyContext.Unload();
            UnhealthyContext.Unload();
        }
    }

    /// <summary>
    /// 测试用插件注册中心替身
    /// </summary>
    /// <remarks>
    /// 替换真实注册中心，Records 喂已安装插件记录，Active 委托自定义激活判定。
    /// 测试把 Active 置假模拟插件消失，安装卸载等写方法不实现。
    /// </remarks>
    private sealed class MonitorRegistry : IFurionPluginRegistry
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

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => Records;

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
    /// 测试用可回收程序集加载上下文
    /// </summary>
    /// <remarks>
    /// ALC 是 .NET 装载插件 dll 的独立容器，卸载时整个容器连同程序集一起释放内存。
    /// 本上下文按可回收创建，Load 返回空，共享运行时程序集走默认上下文解析。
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

    /// <summary>
    /// 第一次发布故意失败的测试事件总线
    /// </summary>
    /// <remarks>
    /// 失败后恢复正常，记录成功发布出去的插件健康变化事件。
    /// </remarks>
    private sealed class FailingOnceEventBus : TestEventBusBase
    {
        /// <summary>
        /// 是否让下一次发布失败
        /// </summary>
        public bool FailNext { get; set; } = true;

        /// <summary>
        /// 成功发布出去的插件健康变化事件
        /// </summary>
        public List<FurionPluginHealthChangedEvent> Published { get; } = [];

        /// <inheritdoc />
        public override IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null) =>
            new NoopSubscription();

        /// <inheritdoc />
        protected override IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler) =>
            new NoopSubscription();

        /// <inheritdoc />
        public override Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
        {
            if (FailNext)
            {
                FailNext = false;
                return Task.FromException(new InvalidOperationException("Fault injection: event publication fails."));
            }

            if (payload is FurionPluginHealthChangedEvent changed)
            {
                Published.Add(changed);
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public override Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    /// <summary>
    /// 不做任何事的取消订阅句柄
    /// </summary>
    private sealed class NoopSubscription : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
