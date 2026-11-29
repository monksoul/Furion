// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Web.Pipeline;
using System.Collections;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件卸载后不留下残留的测试
/// </summary>
/// <remarks>
/// 与串行宿主资源用例共用一把锁，运行时独占宿主资源。
/// 用例真实装卸插件包，等装载插件的容器被回收，机器忙时可能等得较久。
/// 部分用例会人工锚定容器制造不可回收的场面，用来检查待重启登记。
/// </remarks>
public sealed class FurionUninstallResidueTests
{
    /// <summary>
    /// 被测插件标识
    /// </summary>
    private const string PluginId = "residue-plugin";

    /// <summary>
    /// 残留断言使用的事件与请求条数
    /// </summary>
    /// <remarks>
    /// 只验证卸载后订阅与在飞请求清零，不承担规模压测。
    /// 万级规模见规模用例。
    /// </remarks>
    private const int ProbeCount = 100;

    /// <summary>
    /// 卸载残留测试用的事件负载
    /// </summary>
    /// <remarks>
    /// 携带一个序号，验证卸载后事件订阅无残留、消息不再被投递。
    /// </remarks>
    /// <param name="Value">序号</param>
    private sealed record ResidueEvent(int Value);

    /// <summary>
    /// 真实插件卸载后注册中心、事件、执行中请求、目录与装载上下文零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_RealPlugin_LeavesZeroResidue(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var bus = furionApp.App.Services.GetRequiredService<FurionEventBus>();
        var requestTracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();
        var residueDiagnoser = furionApp.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>();

        using var package = CreatePluginPackage();
        var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);

        var loadContext = CaptureLoadContext(runtimeHost);
        await Assert.That(InvokePluginAdd(runtimeHost)).IsEqualTo(5);

        var delivered = 0;
        var subscription = bus.Subscribe<ResidueEvent>((_, _) => { Interlocked.Increment(ref delivered); return Task.CompletedTask; }, PluginId);
        for (var index = 0; index < ProbeCount; index++)
        {
            await bus.PublishAsync(new ResidueEvent(index), cancellationToken);
        }

        await Assert.That(Volatile.Read(ref delivered)).IsEqualTo(ProbeCount);

        var httpContext = new DefaultHttpContext();
        var handles = new FurionPluginRequestIdentity[ProbeCount];
        var requests = new Task[ProbeCount];
        for (var index = 0; index < requests.Length; index++)
        {
            var handle = requestTracker.Register(PluginId, httpContext);
            handles[index] = handle;
            requests[index] = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, handle.Cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    requestTracker.Release(PluginId, handle);
                }
            }, cancellationToken);
        }

        await Assert.That(requestTracker.Count(PluginId)).IsEqualTo(ProbeCount);

        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await Task.WhenAll(requests).WaitAsync(cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);

        var residueReport = residueDiagnoser.Find(PluginId);
        await Assert.That(residueReport).IsNotNull();
        await Assert.That(residueReport!.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
        await Assert.That(residueReport.LoadContextReclaimed).IsTrue();
        await Assert.That(furionApp.App.Services.GetRequiredService<FurionPendingLedger>().GetRestarts().Select(static restart => restart.PluginId)).DoesNotContain(PluginId);

        await Assert.That(registry.IsInstalled(PluginId)).IsFalse();
        await Assert.That(registry.Installed.Select(static item => item.PluginId)).DoesNotContain(PluginId);
        await Assert.That(bus.SubscriptionCount(typeof(ResidueEvent))).IsEqualTo(0);
        await Assert.That(SubscriptionTableContains(bus, typeof(ResidueEvent))).IsFalse();
        await bus.PublishAsync(new ResidueEvent(-1), cancellationToken);
        await Assert.That(Volatile.Read(ref delivered)).IsEqualTo(ProbeCount);
        await Assert.That(requestTracker.Count(PluginId)).IsEqualTo(0);

        await Assert.That(Directory.Exists(record.InstallPath)).IsFalse().Because("Install path should be removed for a reclaimed plugin.");
        await Assert.That(handles).All(handle => handle.Cancellation.IsCancellationRequested);
        subscription.Dispose();
        await AssertCollectedAsync(loadContext);
    }

    /// <summary>
    /// 禁用与卸载共用同一条释放路径，三轮装卸零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAndUninstall_ThreeRounds_LeavesZeroResidue(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var discovery = (FurionDiscoveryStore)furionApp.App.Services.GetRequiredService<IFurionDiscoveryStore>();
        var residueDiagnoser = furionApp.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>();

        for (var round = 0; round < 3; round++)
        {
            using var package = CreatePluginPackage();
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            var record = (await Assert.That(chain).HasSingleItem())!;
            await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
            var observed = await discovery.QueryAsync(new FurionDiscoveryQuery(pluginId: PluginId, limit: 4096), cancellationToken);
            await Assert.That(observed).Contains(item => item.DeclarationKind is FurionDiscoveryDeclarationKind.Native);
            await Assert.That(observed).Contains(item => item.DeclarationKind is FurionDiscoveryDeclarationKind.Manifest && item.ImplementationTypeName == "/ping");

            var loadContext = CaptureLoadContext(runtimeHost);

            await registry.DisableAsync(PluginId, null, cancellationToken);

            await Assert.That(registry.Find(PluginId)!.State).IsEqualTo(FurionPluginState.Disabled);
            await Assert.That(Directory.Exists(record.InstallPath)).IsTrue();
            await AssertCollectedAsync(loadContext);

            await registry.EnableAsync(PluginId, cancellationToken);
            await Assert.That(registry.Find(PluginId)!.State).IsEqualTo(FurionPluginState.Enabled);
            var reloadedContext = await CaptureLoadContextTyped(runtimeHost);

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await registry.DrainReclamationsAsync(PluginId, cancellationToken);

            await AssertResidueEventuallyCleanAsync(residueDiagnoser, reloadedContext, cancellationToken);

            await Assert.That(registry.IsInstalled(PluginId)).IsFalse();
            var roundRestartPending = furionApp.App.Services.GetRequiredService<FurionPendingLedger>().GetRestarts().Any(static restart => restart.PluginId == PluginId);
            await Assert.That(!Directory.Exists(record.InstallPath) || roundRestartPending).IsTrue().Because("Install path should be removed, unless a pending-restart safety net was registered.");
        }
    }

    /// <summary>
    /// 禁用后立即卸载仍保留装载上下文追踪
    /// </summary>
    /// <remarks>
    /// 禁用后宿主不再提供运行时程序集，卸载必须沿用禁用时登记的弱引用。
    /// 测试强引用装载上下文，确保它不会被提前回收。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableThenUninstall_KeepsTrackedLoadContext(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = (FurionPluginRegistry)furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        using var package = CreatePluginPackage();
        _ = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var loadContext = AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!;
        await registry.DisableAsync(PluginId, null, cancellationToken);
        await Assert.That(registry.TryGetTrackedLoadContext(PluginId, out var disabledContext)).IsTrue();
        await Assert.That(disabledContext!.TryGetTarget(out var disabledTarget)).IsTrue();
        await Assert.That(disabledTarget).IsSameReferenceAs(loadContext);

        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await Assert.That(registry.TryGetTrackedLoadContext(PluginId, out var uninstalledContext)).IsTrue();
        await Assert.That(uninstalledContext!.TryGetTarget(out var uninstalledTarget)).IsTrue();
        await Assert.That(uninstalledTarget).IsSameReferenceAs(loadContext);
    }

    /// <summary>
    /// 反复安装、反射调用、卸载，每轮装载上下文都被回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallInvokeUninstall_RepeatedCycles_CollectsEveryLoadContext(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;

        const int cycles = 5;
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            var loadContext = await RunInstallInvokeUninstallCycleAsync(registry, runtimeHost, cancellationToken);
            await AssertCollectedAsync(loadContext);
            await Assert.That(registry.IsInstalled(PluginId)).IsFalse();
        }
    }

    /// <summary>
    /// 禁用后插件归属事件订阅被清除，再发布事件不到达
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_RealPlugin_RemovesOwnedEventSubscriptions(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var bus = furionApp.App.Services.GetRequiredService<FurionEventBus>();
        var residueDiagnoser = furionApp.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>();

        using var package = CreatePluginPackage();
        await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var delivered = 0;
        var subscription = bus.Subscribe<ResidueEvent>((_, _) =>
        {
            Interlocked.Increment(ref delivered);
            return Task.CompletedTask;
        }, PluginId);
        await bus.PublishAsync(new ResidueEvent(1), cancellationToken);
        await Assert.That(Volatile.Read(ref delivered)).IsEqualTo(1);

        await registry.DisableAsync(PluginId, null, cancellationToken);

        await Assert.That(bus.SubscriptionCount(typeof(ResidueEvent))).IsEqualTo(0);
        await Assert.That(SubscriptionTableContains(bus, typeof(ResidueEvent))).IsFalse();
        await bus.PublishAsync(new ResidueEvent(2), cancellationToken);
        await Assert.That(Volatile.Read(ref delivered)).IsEqualTo(1);
        subscription.Dispose();

        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);

        var residueReport = residueDiagnoser.Find(PluginId);
        await Assert.That(residueReport).IsNotNull();
        await Assert.That(residueReport!.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
        await Assert.That(residueReport.LoadContextReclaimed).IsTrue();
        await Assert.That(registry.IsInstalled(PluginId)).IsFalse();
    }

    /// <summary>
    /// 入口程序集未导出插件类型时按契约异常码隔离
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_MissingEntryType_QuarantinesWithContractCode(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var bus = furionApp.App.Services.GetRequiredService<FurionEventBus>();
        var quarantined = new List<FurionPluginQuarantinedEvent>();
        bus.Subscribe<FurionPluginQuarantinedEvent>((e, _) =>
        {
            lock (quarantined)
            {
                quarantined.Add(e);
            }

            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
        var watchdogObservation = FurionWatchdogObservation.Attach(new FurionWatchdogMonitorStore(new FurionWatchdogOptions()), bus);
        try
        {
            using var package = CreateNonPluginPackage();
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Failed);
            await TestWait.WaitUntilAsync(() =>
            {
                lock (quarantined)
                {
                    return quarantined.Count == 1;
                }
            }, TimeSpan.FromSeconds(60), cancellationToken);
            var quarantine = (await Assert.That(quarantined).HasSingleItem())!;
            await Assert.That(quarantine.ReasonCode).IsEqualTo(FurionDefaults.PluginEntryMissingCode);
            await Assert.That(quarantine.Phase).IsEqualTo(FurionDefaults.WatchdogStartupPhase);
        }
        finally
        {
            watchdogObservation.Dispose();
        }
    }

    /// <summary>
    /// 人工锚定装载上下文制造不可回收根时，卸载登记待重启，释放锚后回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_UnreclaimableRoot_MarksRestartPending_AndCollectsAfterAnchorReleased(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            ConfigureShortTimeouts(options);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;

        AssemblyLoadContext? anchor = null;
        WeakReference loadContext = null!;
        try
        {
            using var package = CreatePluginPackage();
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var assembly = runtimeHost.GetAssembly(PluginId)!;
            anchor = AssemblyLoadContext.GetLoadContext(assembly)!;
            loadContext = new WeakReference(anchor);

            await UninstallWhileAnchoredAsync(registry, anchor, cancellationToken);

            await Assert.That(registry.IsInstalled(PluginId)).IsFalse();
            var pending = (await Assert.That(registry.PendingRestarts).HasSingleItem(item => item.PluginId == PluginId))!;
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
            await Assert.That(loadContext.IsAlive).IsTrue().Because("The anchored load context must stay alive so the host reports restart pending rather than a false clean.");
        }
        finally
        {
            anchor = null;
            await AssertCollectedAsync(loadContext);
        }

        await Assert.That(loadContext!.IsAlive).IsFalse().Because("The load context must be collected once the artificial anchor is released.");
    }

    /// <summary>
    /// 缓存驱逐不完整时不安卸载装载上下文并登记待重启
    /// </summary>
    /// <remarks>
    /// 锚点超时说明仍有后台线程强持装载上下文，此时强行卸载既回收不了，也会让日志谎称已卸载。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivation_WithIncompleteCacheEviction_RegistersRestartAndRetainsContext(CancellationToken cancellationToken)
    {
        var anchor = new BlockingCacheAnchor();
        using var furionApp = TestHelpers.CreateApp(
            configure: options =>
            {
                ConfigureShortTimeouts(options);
                options.PluginHost.CacheEvictionBudget = TimeSpan.FromMilliseconds(300);
            },
            configureServices: services => services.AddSingleton<IFurionCacheAnchor>(anchor));
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        try
        {
            using var package = CreatePluginPackage();
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            var assembly = runtimeHost.GetAssembly(PluginId)!;
            var loadContext = new WeakReference(AssemblyLoadContext.GetLoadContext(assembly)!);

            _ = await registry.DisableAsync(PluginId, null, cancellationToken);

            var pending = (await Assert.That(registry.PendingRestarts).HasSingleItem(item => item.PluginId == PluginId))!;
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonDisable);
            await Assert.That(loadContext.IsAlive).IsTrue()
                .Because("an incomplete cache eviction must keep the load context and mark the plugin restart-pending.");
        }
        finally
        {
            anchor.Release();
        }
    }

    /// <summary>
    /// 停用被推迟时不由后台回收越权驱逐缓存
    /// </summary>
    /// <remarks>
    /// 宿主在停用阶段判定不能安全释放时会跳过缓存驱逐并登记待重启，判定依据是在途请求未在宽限内排空。
    /// 此时插件代码仍在运行，后台回收再补一次驱逐既违背宿主的判定，也对仍在执行的请求不安全。
    /// 缓存驱逐只由宿主在释放点执行，后台回收不得越权补做。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeferredDeactivation_DoesNotRunCacheEvictionOutsideTheHost(CancellationToken cancellationToken)
    {
        var countingAnchor = new CountingCacheAnchor();
        using var furionApp = TestHelpers.CreateApp(
            configure: options =>
            {
                ConfigureShortTimeouts(options);
                options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
            },
            configureServices: services => services.AddSingleton<IFurionCacheAnchor>(countingAnchor));
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var requestTracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();

        FurionPluginRequestIdentity? handle = null;
        AssemblyLoadContext? anchor = null;
        WeakReference? loadContext = null;
        try
        {
            using var package = CreatePluginPackage();
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var assembly = runtimeHost.GetAssembly(PluginId)!;
            anchor = AssemblyLoadContext.GetLoadContext(assembly)!;
            loadContext = new WeakReference(anchor);

            handle = requestTracker.Register(PluginId, new DefaultHttpContext());

            await UninstallWhileAnchoredAsync(registry, anchor, cancellationToken);

            await Assert.That(requestTracker.ActiveCount(PluginId)).IsEqualTo(1)
                .Because("The in-flight request must still be counted so the host defers release instead of releasing the plugin.");
            var pending = (await Assert.That(registry.PendingRestarts).HasSingleItem(item => item.PluginId == PluginId))!;
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
            await Assert.That(countingAnchor.Evictions(PluginId)).IsEqualTo(0)
                .Because("Cache anchors are evicted only by the host at its release point; when the host defers release, background reclamation must not evict them.");
        }
        finally
        {
            if (handle is not null)
            {
                requestTracker.Release(PluginId, handle);
            }

            anchor = null;
            if (loadContext is not null)
            {
                await AssertCollectedAsync(loadContext);
            }
        }
    }

    /// <summary>
    /// 永不返回的缓存锚点
    /// </summary>
    private sealed class BlockingCacheAnchor : IFurionCacheAnchor
    {
        /// <summary>
        /// 释放信号
        /// </summary>
        private readonly ManualResetEventSlim _release = new(false);

        /// <summary>
        /// 锚点持有的插件程序集，使装载上下文在释放前保持存活
        /// </summary>
        private Assembly? _pinnedAssembly;

        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            Interlocked.Increment(ref Invocations);
            _pinnedAssembly = context.PluginAssembly;
            _release.Wait(TimeSpan.FromSeconds(30));
        }

        /// <summary>
        /// 被调用次数
        /// </summary>
        public static int Invocations;

        /// <summary>
        /// 释放阻塞的锚点线程
        /// </summary>
        public void Release()
        {
            _pinnedAssembly = null;
            _release.Set();
        }
    }

    /// <summary>
    /// 设置较短的启动、关停与卸载超时
    /// </summary>
    /// <param name="options">大脑配置</param>
    private static void ConfigureShortTimeouts(FurionOptions options)
    {
        options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(2);
        options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(2);
        options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(15);
        options.PluginHost.UnloadPollInterval = TimeSpan.FromMilliseconds(50);
    }

    /// <summary>
    /// 执行单轮安装、反射调用、卸载并返回装载上下文弱引用
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="host">插件运行宿主</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RunInstallInvokeUninstallCycleAsync(IFurionPluginRegistry registry, FurionPluginRuntimeHost host, CancellationToken cancellationToken)
    {
        using var package = CreatePluginPackage();
        var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(chain).HasSingleItem();
        var loadContext = CaptureLoadContext(host);
        var pluginType = host.GetAssembly(PluginId)!.GetType("Furion.TestPlugin.FurionTestPlugin", throwOnError: true)!;
        await Assert.That((int)pluginType.GetMethod("Add")!.Invoke(null, [2, 3])!).IsEqualTo(5);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        return loadContext;
    }

    /// <summary>
    /// 持有装载上下文强引用并执行卸载，回收窗口内人工根存活
    /// </summary>
    /// <remarks>
    /// 回收在后台推进，调用方保持人工根存活到回收窗口期满，卸载才会对未回收登记待重启。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="anchor">被锚定的插件装载上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task UninstallWhileAnchoredAsync(IFurionPluginRegistry registry, AssemblyLoadContext anchor, CancellationToken cancellationToken)
    {
        await registry.UninstallAsync("residue-plugin", null, cancellationToken);

        var reclaim = registry.DrainReclamationsAsync("residue-plugin", cancellationToken);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!reclaim.IsCompleted && DateTime.UtcNow < deadline)
        {
            _ = anchor.Name;
            await Task.Delay(50, cancellationToken);
        }

        await reclaim.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
    }

    /// <summary>
    /// 读取订阅表是否仍持有事件类型键
    /// </summary>
    /// <param name="bus">事件总线</param>
    /// <param name="eventType">事件类型</param>
    /// <returns>仍持有返回真</returns>
    private static async Task<bool> SubscriptionTableContains(FurionEventBus bus, Type eventType)
    {
        var field = typeof(FurionEventBus).GetField("_subscriptions", BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(field).IsNotNull();
        return ((IDictionary)field!.GetValue(bus)!).Contains(eventType);
    }

    /// <summary>
    /// 断言插件已装载并创建装载上下文弱引用
    /// </summary>
    /// <param name="host">运行宿主</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CaptureLoadContext(FurionPluginRuntimeHost host) =>
        PluginResidueAssertions.CaptureLoadContext(host, PluginId);

    /// <summary>
    /// 反射调用插件入口方法，调用结束不把插件类型留在测试栈帧
    /// </summary>
    /// <param name="host">运行宿主</param>
    /// <returns>插件 Add 方法的返回值</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int InvokePluginAdd(FurionPluginRuntimeHost host)
    {
        var pluginType = host.GetAssembly(PluginId)!.GetType("Furion.TestPlugin.FurionTestPlugin", throwOnError: true)!;
        return (int)pluginType.GetMethod("Add")!.Invoke(null, [2, 3])!;
    }

    /// <summary>
    /// 创建已装载插件装载上下文的强类型弱引用
    /// </summary>
    /// <param name="host">运行宿主</param>
    /// <returns>装载上下文的强类型弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference<AssemblyLoadContext>> CaptureLoadContextTyped(FurionPluginRuntimeHost host)
    {
        var assembly = host.GetAssembly(PluginId)!;
        await Assert.That(assembly).IsNotNull();
        return new WeakReference<AssemblyLoadContext>(AssemblyLoadContext.GetLoadContext(assembly)!);
    }

    /// <summary>
    /// 等装载上下文在限定时间内被回收
    /// </summary>
    /// <param name="loadContext">装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static Task AssertCollectedAsync(WeakReference loadContext, CancellationToken cancellationToken = default) =>
        PluginResidueAssertions.AssertCollectedAsync(loadContext, "The plugin load context was not collected after uninstall.", cancellationToken);

    /// <summary>
    /// 限时重算残留报告，直到装载上下文回收后定为 Clean
    /// </summary>
    /// <param name="diagnoser">残留诊断器</param>
    /// <param name="contextReference">装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertResidueEventuallyCleanAsync(FurionPluginResidueDiagnoser diagnoser, WeakReference<AssemblyLoadContext> contextReference, CancellationToken cancellationToken)
    {
        FurionPluginResidueReport report = default!;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            report = await diagnoser.DiagnoseHotUnloadAsync(PluginId, contextReference, cancellationToken: cancellationToken);
            if (report.Status == FurionPluginResidueStatus.Clean)
            {
                await Assert.That(report.LoadContextReclaimed).IsTrue();
                return;
            }

            await Task.Delay(200, cancellationToken);
        }

        await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
    }

    /// <summary>
    /// 构建入口程序集未导出插件类型的包
    /// </summary>
    /// <returns>包流</returns>
    private static MemoryStream CreateNonPluginPackage()
    {
        var manifest = TestHelpers.Manifest("ghost-entry", entry: "Furion.TestPlugin.Dependency.dll");
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            WriteEntry(zip, "Furion.TestPlugin.Dependency.dll", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.Dependency.dll")));
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 构建含真实插件程序集的包
    /// </summary>
    /// <returns>包流</returns>
    private static MemoryStream CreatePluginPackage()
    {
        var manifest = new FurionPluginManifest
        {
            Id = PluginId,
            Name = PluginId + "-name",
            Version = "1.0.0",
            Entry = "Furion.TestPlugin.dll",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/ping", Text = "pong", Anonymous = true }]
        };
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in new[] { "Furion.TestPlugin.dll", "Furion.TestPlugin.deps.json", "Furion.TestPlugin.Dependency.dll" })
            {
                WriteEntry(zip, file, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file)));
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 记录被驱逐次数的缓存锚点桩
    /// </summary>
    private sealed class CountingCacheAnchor : IFurionCacheAnchor
    {
        /// <summary>
        /// 按插件标识累计的驱逐次数
        /// </summary>
        private readonly ConcurrentDictionary<string, int> _evictions = new(StringComparer.Ordinal);

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException">context 为 null 时抛出</exception>
        public void Evict(FurionCacheEvictionContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            _evictions.AddOrUpdate(context.PluginId, 1, static (_, current) => current + 1);
        }

        /// <summary>
        /// 读取指定插件被驱逐的次数
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <returns>已执行次数，没有记录时为零</returns>
        public int Evictions(string pluginId) => _evictions.TryGetValue(pluginId, out var count) ? count : 0;
    }

    /// <summary>
    /// 写入包条目
    /// </summary>
    /// <param name="zip">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目字节</param>
    private static void WriteEntry(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using var target = entry.Open();
        target.Write(content, 0, content.Length);
    }
}
