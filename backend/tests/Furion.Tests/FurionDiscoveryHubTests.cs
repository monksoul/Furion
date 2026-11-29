// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 检查自动发现中枢对动态来源的登记、装载、退役与回收
/// </summary>
/// <remarks>
/// 自动发现中枢把动态来源里符合条件的类型找出来并登记。
/// ALC 指程序集加载上下文，是 .NET 装载程序集并支持整体卸载的容器。
/// 来源指纹是内容标识，指纹不变不重复装载，指纹变化时新内容装载成功后才退役旧内容。
/// 单个类型装载失败只跳过这个类型，同来源其他类型继续装载。
/// 来源退役时按登记逆序释放句柄，ALC 随后可被回收。
/// </remarks>
public sealed class FurionDiscoveryHubTests
{
    /// <summary>
    /// 动态来源内的事件处理器被发现并装载，来源注销后订阅全部撤销
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DynamicSource_DiscoversAndLoadsParticipantsThenRetires(CancellationToken cancellationToken)
    {
        var directory = CreateDynamicSourceDirectory();
        try
        {
            var assembly = LoadDynamicSource(directory);
            var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
            var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            var hub = new FurionDiscoveryHub(bus, store);
            var services = new ServiceCollection().BuildServiceProvider();
            await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, NullLogger.Instance));

            var registration = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("dynamic-plugin", "dynamic-source", assembly, "hash-1"));

            await Assert.That(registration.Registered).IsTrue();
            await Assert.That(registration.Loaded).IsEqualTo(1);
            await Assert.That(registration.Failed).IsEqualTo(0);
            await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(1);

            var records = await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "dynamic-plugin", limit: 4096), cancellationToken);
            await Assert.That(records).Contains(record => record.DeclarationKind is FurionDiscoveryDeclarationKind.Interface
                && record.Family == FurionDiscoveryFamilyNames.EventHandler
                && record.ContractTypeName == typeof(FurionPluginInstalledEvent).FullName);

            registration.Dispose();
            await hub.DrainDeferredRetirementsAsync(cancellationToken);

            await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(0);
            await Assert.That(hub.GetSources("dynamic-plugin")).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 声明锁被占用时注销立即摘除来源登记，句柄在锁释放后回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unregister_WhenDeclarationGateBusy_DetachesSourceImmediately(CancellationToken cancellationToken)
    {
        var directory = CreateDynamicSourceDirectory();
        try
        {
            var assembly = LoadDynamicSource(directory);
            var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
            var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            var hub = new FurionDiscoveryHub(bus, store);
            var services = new ServiceCollection().BuildServiceProvider();
            await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, NullLogger.Instance));
            var registration = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("dynamic-plugin", "dynamic-source", assembly, "hash-1"));
            await Assert.That(hub.GetSources("dynamic-plugin")).HasSingleItem();

            var gateField = typeof(FurionDiscoveryHub).GetField("_gate", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var gate = (await Assert.That(gateField.GetValue(hub)).IsTypeOf<FurionDiscoveryGate>())!;
            var lease = (await gate.AcquireExclusiveAsync(TimeSpan.FromSeconds(5)))!;
            Task? disposal = null;
            disposal = Task.Run(registration.Dispose, cancellationToken);
            var unregisterStarted = Stopwatch.GetTimestamp();
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline && hub.GetSources("dynamic-plugin").Count != 0)
            {
                await Task.Delay(20, cancellationToken);
            }

            await Assert.That(hub.GetSources("dynamic-plugin")).IsEmpty();
            await Assert.That(hub.GetTypes("dynamic-plugin")).IsEmpty();
            await Assert.That(Stopwatch.GetElapsedTime(unregisterStarted) < TimeSpan.FromSeconds(1)).IsTrue().Because("unregister must not wait on the declaration gate");
            lease.Dispose();
            await disposal!.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            await hub.DrainDeferredRetirementsAsync(cancellationToken);
            await Assert.That(hub.GetSources("dynamic-plugin")).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 事件处理器构造函数挂死时在激活限时内跳过这个类型，同来源其他处理器正常装载
    /// </summary>
    [Test]
    public async Task RegisterSource_HangingHandlerConstructor_SkipsTypeAndLoadsRest()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Furion;

            public sealed class HangHandler : IFurionEventHandler<FurionPluginInstalledEvent>
            {
                public static readonly ManualResetEventSlim Gate = new ManualResetEventSlim(false);
                public HangHandler() { Gate.Wait(System.TimeSpan.FromSeconds(30)); }
                public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
            }

            public sealed class OkHandler : IFurionEventHandler<FurionPluginInstalledEvent>
            {
                public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
            }
            """;
        var directory = TestHelpers.CreateTempDirectory();
        Assembly? assembly = null;
        FurionPluginLoadContext? context = null;
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Handlers.cs"), source);
            var fileName = FurionTestPluginCompiler.Compile(directory, "hang-source", ["snippets/**"]);
            var assemblyPath = Path.Combine(directory, fileName);
            context = new FurionPluginLoadContext("hang-source", assemblyPath);
            assembly = context.LoadFromAssemblyPath(assemblyPath);

            var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            var services = new ServiceCollection().BuildServiceProvider();
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    StartupTimeout = TimeSpan.FromMilliseconds(200),
                },
            };
            var hub = new FurionDiscoveryHub(bus, null, NullLogger<FurionDiscoveryHub>.Instance, TimeProvider.System, options);
            await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, NullLogger.Instance));

            var stopwatch = Stopwatch.StartNew();
            var registration = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("hang-plugin", "hang-source", assembly, "hash-hang"));
            stopwatch.Stop();

            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(30)).IsTrue().Because($"The hanging handler must be skipped within the activation timeout, but took {stopwatch.Elapsed.TotalSeconds:0.##}s.");
            await Assert.That(registration.Loaded).IsEqualTo(1);
            await Assert.That(registration.Failed).IsEqualTo(1);
            await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(1);
        }
        finally
        {
            if (assembly is not null)
            {
                var gate = assembly.GetType("HangHandler", throwOnError: false)?.GetField("Gate", BindingFlags.Public | BindingFlags.Static);
                (gate?.GetValue(null) as ManualResetEventSlim)?.Set();
            }

            context?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 事件处理器构造函数抛错时记录装载失败并跳过这个类型，同来源其他处理器正常装载
    /// </summary>
    [Test]
    public async Task RegisterSource_ThrowingHandlerConstructor_LogsFailureAndLoadsRest()
    {
        const string source = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using Furion;

            public sealed class OkHandler : IFurionEventHandler<FurionPluginInstalledEvent>
            {
                public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
            }

            public sealed class ThrowHandler : IFurionEventHandler<FurionPluginInstalledEvent>
            {
                public ThrowHandler() { throw new InvalidOperationException("ctor boom"); }
                public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
            }
            """;
        var directory = TestHelpers.CreateTempDirectory();
        FurionPluginLoadContext? context = null;
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Handlers.cs"), source);
            var fileName = FurionTestPluginCompiler.Compile(directory, "throw-source", ["snippets/**"]);
            var assemblyPath = Path.Combine(directory, fileName);
            context = new FurionPluginLoadContext("throw-source", assemblyPath);
            var assembly = context.LoadFromAssemblyPath(assemblyPath);

            var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            var services = new ServiceCollection().BuildServiceProvider();
            var logger = new HubRecordingLogger();
            var hub = new FurionDiscoveryHub(bus, null, logger);
            await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, NullLogger.Instance));

            var registration = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("throw-plugin", "throw-source", assembly, "hash-throw"));

            await Assert.That(registration.Loaded).IsEqualTo(1);
            await Assert.That(registration.Failed).IsEqualTo(1);
            await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(1);
            await Assert.That(logger.Messages).Contains(message => message.Contains("failed to load type", StringComparison.Ordinal));
        }
        finally
        {
            context?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 同一来源指纹不变不重装
    /// </summary>
    [Test]
    public async Task RegisterSource_SameFingerprint_SkipsReload()
    {
        var loads = 0;
        var hub = new FurionDiscoveryHub();
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.load", _ => { loads++; return null; }, contractType: typeof(IDisposable)));
        var source = FurionDiscoverySource.FromPluginAssembly("probe-plugin", typeof(FurionDiscoveryHubTests).Assembly);

        using var first = await hub.RegisterSourceAsync(source);
        var loaded = loads;
        using var second = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("probe-plugin", typeof(FurionDiscoveryHubTests).Assembly));

        await Assert.That(loaded > 0).IsTrue();
        await Assert.That(loads).IsEqualTo(loaded);
        await Assert.That(second.Registered).IsTrue();
        await Assert.That(second.Loaded).IsEqualTo(loaded);
        await Assert.That(hub.GetSources("probe-plugin")).HasSingleItem();
    }

    /// <summary>
    /// 指纹变化先装载新内容，成功后再退役旧内容
    /// </summary>
    [Test]
    public async Task RegisterSource_FingerprintChanged_LoadsNewContentBeforeRetiringOld()
    {
        var order = new List<string>();
        var firstAssembly = typeof(FurionDiscoveryHubTests).Assembly;
        var secondAssembly = typeof(FurionDiscoverySource).Assembly;
        var hub = new FurionDiscoveryHub();
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.swap", match =>
        {
            order.Add(string.Equals(match.Source.ContentFingerprint, "hash-b", StringComparison.Ordinal) ? "load-new" : "load-old");
            return new RecordingHandle(_ => order.Add(string.Equals(match.Source.ContentFingerprint, "hash-b", StringComparison.Ordinal) ? "release-new" : "release-old"));
        }, contractType: typeof(IDisposable)));

        var first = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("swap-plugin", "artifact", firstAssembly, "hash-a"));
        var second = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("swap-plugin", "artifact", secondAssembly, "hash-b"));

        await Assert.That(first.Registered).IsTrue();
        await Assert.That(second.Registered).IsTrue();
        await Assert.That(order).Contains("release-old");
        await Assert.That(order.IndexOf("load-new") < order.IndexOf("release-old")).IsTrue().Because("The newer content must be loaded first.");
        await Assert.That((await Assert.That(hub.GetSources("swap-plugin")).HasSingleItem())!.Assembly).IsSameReferenceAs(secondAssembly);
        first.Dispose();
        await Assert.That(hub.GetSources("swap-plugin")).HasSingleItem();
    }

    /// <summary>
    /// 装载失败时保留已装载内容并把失败写进观测账
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterSource_LoadFailure_KeepsPreviousContentAndRecordsFailure(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var hub = new FurionDiscoveryHub(store: store);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.failure", match => string.Equals(match.Source.ContentFingerprint, "hash-b", StringComparison.Ordinal) ? throw new InvalidOperationException("load failed") : (IFurionDiscoveryLoadHandle?)null, contractType: typeof(IDisposable)));
        var previous = TestHelpers.DiscoverySource("failure-plugin", "artifact", typeof(FurionDiscoveryHubTests).Assembly, "hash-a");
        using var first = await hub.RegisterSourceAsync(previous);

        using var second = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("failure-plugin", "artifact", typeof(FurionDiscoverySource).Assembly, "hash-b"));

        await Assert.That(second.Registered).IsTrue();
        await Assert.That(second.Failed > 0).IsTrue();
        await Assert.That(second.Loaded).IsEqualTo(0);
        await Assert.That((await Assert.That(hub.GetSources("failure-plugin")).HasSingleItem())!.Assembly).IsSameReferenceAs(previous.Assembly);
        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "failure-plugin", limit: 4096), cancellationToken)).Contains(record => record.Status is FurionDiscoveryStatus.Failed && record.FailureCode == FurionDefaults.DiscoveryDeclarationFailedCode);
    }

    /// <summary>
    /// 来源退役按登记顺序逆序释放句柄并回调卸载
    /// </summary>
    [Test]
    public async Task Retire_ReleasesHandlesInReverseOrderThenUnloads()
    {
        var released = new List<int>();
        var unloaded = new List<string>();
        var hub = new FurionDiscoveryHub();
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.first", _ => new RecordingHandle(_ => released.Add(1)), manifestTypeNames: [typeof(LayeredAllFacesType).FullName!]));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.second", _ => new RecordingHandle(_ => released.Add(2)), manifestTypeNames: [typeof(LayeredAttributeType).FullName!], unload: (source, _) => unloaded.Add(source.SourceId)));
        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("retire-plugin", typeof(FurionDiscoveryHubTests).Assembly));

        registration.Dispose();
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);

        await Assert.That(released).IsEquivalentTo([2, 1], CollectionOrdering.Matching);
        await Assert.That((await Assert.That(unloaded).HasSingleItem())!).IsEqualTo("retire-plugin");
        await Assert.That(hub.GetSources("retire-plugin")).IsEmpty();
        registration.Dispose();
    }

    /// <summary>
    /// 动态产物退役撤销全部登记
    /// </summary>
    [Test]
    public async Task DynamicRetirement_RetiresAllRegistrations()
    {
        var released = 0;
        var hub = new FurionDiscoveryHub();
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.dynamic", _ => new RecordingHandle(_ => released++), contractType: typeof(IDisposable)));
        var registration = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("dynamic-plugin", "artifact", typeof(FurionDiscoveryHubTests).Assembly, "hash-1"));

        registration.Dispose();
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);

        await Assert.That(released > 0).IsTrue();
        await Assert.That(hub.GetSources("dynamic-plugin")).IsEmpty();
    }

    /// <summary>
    /// 退役缘由区分禁用、卸载与动态产物退役并逐条传给撤销面
    /// </summary>
    /// <remarks>
    /// 延后退役在后台投递，逐条排空让三条缘由按登记顺序到达撤销面。
    /// </remarks>
    [Test]
    public async Task Retire_CarriesReasonToRevocation()
    {
        var reasons = new List<FurionDiscoveryRetireReason>();
        var hub = new FurionDiscoveryHub();
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.reason", _ => new RecordingHandle(reasons.Add), manifestTypeNames: [typeof(LayeredAllFacesType).FullName!]));
        var assembly = typeof(FurionDiscoveryHubTests).Assembly;
        var disabled = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("reason-disabled", "reason-disabled", assembly, "hash-disabled"));
        var uninstalled = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("reason-uninstalled", "reason-uninstalled", assembly, "hash-uninstalled"));
        var retired = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("reason-retired", "artifact", assembly, "hash-1"));

        disabled.Release(FurionDiscoveryRetireReason.Disabled);
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);
        uninstalled.Release(FurionDiscoveryRetireReason.Uninstalled);
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);
        retired.Dispose();
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);

        await Assert.That(reasons).IsEquivalentTo([FurionDiscoveryRetireReason.Disabled, FurionDiscoveryRetireReason.Uninstalled, FurionDiscoveryRetireReason.Retired], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 单个参与者抛异常不阻断其他参与者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterSource_OneParticipantThrows_OtherParticipantsContinue(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var hub = new FurionDiscoveryHub(store: store);
        var loaded = 0;
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("alpha.throwing", _ => throw new InvalidOperationException("participant failed"), contractType: typeof(IDisposable)));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("beta.healthy", _ => { loaded++; return null; }, contractType: typeof(IDisposable)));

        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("isolated-plugin", typeof(FurionDiscoveryHubTests).Assembly));

        await Assert.That(loaded > 0).IsTrue();
        await Assert.That(registration.Failed > 0).IsTrue();
        await Assert.That(registration.Loaded > 0).IsTrue();
        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "isolated-plugin", limit: 4096), cancellationToken)).Contains(record => record.Family == "alpha.throwing" && record.Status is FurionDiscoveryStatus.Failed);
        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "isolated-plugin", limit: 4096), cancellationToken)).Contains(record => record.Family == "beta.healthy" && record.Status is FurionDiscoveryStatus.Active);
    }

    /// <summary>
    /// 同一类型多面命中按清单声明、特性、接口依次判定
    /// </summary>
    [Test]
    public async Task Declaration_MultipleFaces_ManifestWinsThenAttributeThenInterface()
    {
        var matches = new List<FurionDiscoveryMatch>();
        var hub = new FurionDiscoveryHub();
        await hub.DeclareAsync(new FurionDiscoveryDeclaration(
            "layered.probe",
            match =>
            {
                matches.Add(match);
                return null;
            },
            contractType: typeof(ILayeredContract),
            attributeType: typeof(LayeredMarkerAttribute),
            manifestTypeNames: [typeof(LayeredAllFacesType).FullName!]));
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("layered-plugin", typeof(FurionDiscoveryHubTests).Assembly));

        var manifest = (await Assert.That(matches).HasSingleItem(match => match.Type == typeof(LayeredAllFacesType)))!;
        var attribute = (await Assert.That(matches).HasSingleItem(match => match.Type == typeof(LayeredAttributeType)))!;
        var contract = (await Assert.That(matches).HasSingleItem(match => match.Type == typeof(LayeredContractType)))!;
        await Assert.That(manifest.Signal).IsEqualTo(FurionDiscoveryDeclarationKind.Manifest);
        await Assert.That(manifest.Evidence).IsEqualTo(typeof(LayeredAllFacesType).FullName);
        await Assert.That(attribute.Signal).IsEqualTo(FurionDiscoveryDeclarationKind.Attribute);
        await Assert.That(attribute.Evidence).IsEqualTo(typeof(LayeredMarkerAttribute).FullName);
        await Assert.That(contract.Signal).IsEqualTo(FurionDiscoveryDeclarationKind.Interface);
        await Assert.That(contract.Evidence).IsEqualTo(typeof(ILayeredContract).FullName);
    }

    /// <summary>
    /// 后登记的声明对既有来源补齐装载
    /// </summary>
    [Test]
    public async Task Declare_AfterSourceRegistered_LoadsExistingSources()
    {
        var loaded = 0;
        var hub = new FurionDiscoveryHub();
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("late-plugin", typeof(FurionDiscoveryHubTests).Assembly));

        await hub.DeclareAsync(new FurionDiscoveryDeclaration("late.declaration", _ => { loaded++; return null; }, manifestTypeNames: [typeof(LayeredAllFacesType).FullName!]));

        await Assert.That(loaded).IsEqualTo(1);
    }

    /// <summary>
    /// 来源退役后动态程序集随可回收装载上下文回收
    /// </summary>
    [Test]
    public async Task RetiredDynamicSource_ReleasesCollectibleLoadContext()
    {
        var directory = CreateDynamicSourceDirectory();
        try
        {
            var reference = await RegisterAndRetireDynamicSource(directory);
            TestHelpers.WaitForCollection(reference);
            await Assert.That(reference.IsAlive).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证来源与声明参数校验
    /// </summary>
    [Test]
    public async Task DiscoveryModel_InvalidArguments_Throw()
    {
        var hub = new FurionDiscoveryHub();
        var exception = (await Assert.That(() => hub.DeclareAsync(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("declaration");
        var exception2 = (await Assert.That(async () => await hub.RegisterSourceAsync(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("source");
        var exception4 = (await Assert.That(() => hub.Unregister(null!, FurionDiscoveryRetireReason.Uninstalled)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("entry");
        var exception5 = (await Assert.That(() => hub.ScanTypes(" ", typeof(IDisposable))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("pluginId");
        var exception6 = (await Assert.That(() => hub.ScanTypes("plugin", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("contractType");
        var exception7 = (await Assert.That(() => hub.ScanAttributedTypes("plugin", typeof(string))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception7.ParamName).IsEqualTo("attributeType");
        var exception8 = (await Assert.That(() => hub.ScanAttributedTypes("plugin", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception8.ParamName).IsEqualTo("attributeType");
        var exception9 = (await Assert.That(() => hub.GetSources(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception9.ParamName).IsEqualTo("pluginId");
        var exception10 = (await Assert.That(() => hub.GetTypes(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception10.ParamName).IsEqualTo("pluginId");

        var exception11 = (await Assert.That(() => new FurionDiscoveryDeclaration(" ", _ => null, contractType: typeof(IDisposable))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception11.ParamName).IsEqualTo("name");
        var exception12 = (await Assert.That(() => new FurionDiscoveryDeclaration("probe", null!, contractType: typeof(IDisposable))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception12.ParamName).IsEqualTo("load");
        var exception13 = (await Assert.That(() => new FurionDiscoveryDeclaration("probe", _ => null, attributeType: typeof(string))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception13.ParamName).IsEqualTo("attributeType");
        var exception14 = (await Assert.That(() => new FurionDiscoveryDeclaration("probe", _ => null)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception14.ParamName).IsEqualTo("contractType");

        var exception15 = (await Assert.That(() => FurionDiscoverySource.FromPluginAssembly(" ", typeof(FurionDiscoveryHubTests).Assembly)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception15.ParamName).IsEqualTo("pluginId");
        var exception16 = (await Assert.That(() => FurionDiscoverySource.FromPluginAssembly("plugin", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception16.ParamName).IsEqualTo("assembly");
    }

    /// <summary>
    /// 验证特性构造函数挂死不会阻塞声明闸
    /// </summary>
    /// <remarks>
    /// 声明匹配只读特性元数据，不实例化插件特性。
    /// 用例给声明等待另设 2 秒上限，然后放行特性构造。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declare_AttributeConstructorHangs_DoesNotBlockDeclarationGate(CancellationToken cancellationToken)
    {
        var hub = new FurionDiscoveryHub();
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("hanging-attribute-plugin", typeof(FurionDiscoveryHubTests).Assembly));
        var declaration = new FurionDiscoveryDeclaration("hanging.attribute", _ => null, attributeType: typeof(HangingMarkerAttribute));

        var declare = Task.Run(() => hub.DeclareAsync(declaration), cancellationToken);
        var finished = await Task.WhenAny(declare, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
        var completedBeforeRelease = ReferenceEquals(finished, declare);
        HangingMarkerAttribute.ReleaseConstructor();
        await declare.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(completedBeforeRelease).IsTrue()
            .Because("declaration matching must not run the constructor of a plugin attribute, otherwise a hanging constructor blocks the declaration gate.");
        await Assert.That(HangingMarkerAttribute.ConstructorCalls).IsEqualTo(0)
            .Because("attribute matching must inspect CustomAttributeData instead of instantiating the attribute.");

        var nextDeclaration = hub.DeclareAsync(new FurionDiscoveryDeclaration("hanging.attribute.next", _ => null, manifestTypeNames: [typeof(LayeredAllFacesType).FullName!]));
        var nextFinished = await Task.WhenAny(nextDeclaration, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
        await Assert.That(nextFinished).IsSameReferenceAs(nextDeclaration)
            .Because("the declaration gate must be released after a hanging attribute is skipped.");
    }

    /// <summary>
    /// 验证装载超时被放弃的句柄在撤销失败时被观察并计入残留诊断
    /// </summary>
    /// <remarks>
    /// 装载超时后装载任务继续运行，返回的句柄在任务结束后撤销。
    /// 撤销失败时记警告并计入残留诊断。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declaration_LoadCompletesAfterTimeout_HandleReleaseFailureIsObserved(CancellationToken cancellationToken)
    {
        var logger = new HubRecordingLogger();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromMilliseconds(100) }
        };
        var hub = new FurionDiscoveryHub(logger: logger, options: options);
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("slow-load-plugin", typeof(FurionDiscoveryHubTests).Assembly));
        var releaseAttempted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFailures = 0;
        var declaration = new FurionDiscoveryDeclaration(
            "slow.load",
            _ =>
            {
                cancellationToken.WaitHandle.WaitOne(400);
                return new RecordingHandle(_ =>
                {
                    Interlocked.Increment(ref releaseFailures);
                    releaseAttempted.TrySetResult();
                    throw new InvalidOperationException("handle release failed");
                });
            },
            manifestTypeNames: [typeof(LayeredAllFacesType).FullName!],
            activatesPluginAtLoad: true);

        var declare = hub.DeclareAsync(declaration);
        var finished = await Task.WhenAny(declare, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
        await Assert.That(finished).IsSameReferenceAs(declare)
            .Because("a timed-out load must be abandoned within the configured activation window instead of blocking the declaration.");

        await releaseAttempted.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(Volatile.Read(ref releaseFailures)).IsEqualTo(1);
        await Assert.That(hub.AbandonedHandleReleaseFailureCount).IsEqualTo(1)
            .Because("a failed handle release after a watchdog timeout must be counted in the residual diagnostics.");
        await Assert.That(logger.Messages).Contains(message => message.Contains("handle", StringComparison.OrdinalIgnoreCase)
            && message.Contains("slow-load-plugin", StringComparison.Ordinal))
            .Because("a failed handle release must be reported as a warning that names the plugin.");
    }

    /// <summary>
    /// 登记动态来源并在方法帧内退役
    /// </summary>
    /// <remarks>
    /// 禁止内联，方法内不保留局部强引用。
    /// </remarks>
    /// <param name="directory">动态来源目录</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RegisterAndRetireDynamicSource(string directory)
    {
        var assembly = LoadDynamicSource(directory);
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var hub = new FurionDiscoveryHub(bus, new FurionDiscoveryStore(new FurionDiscoveryOptions()));
        await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, NullLogger.Instance));
        var weak = new WeakReference(AssemblyLoadContext.GetLoadContext(assembly)!);
        var registration = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("reclaim-plugin", "dynamic-source", assembly, "hash-1"));
        await Assert.That(registration.Loaded > 0).IsTrue();
        registration.Dispose();
        await Assert.That(hub.GetSources("reclaim-plugin")).IsEmpty();
        return weak;
    }

    /// <summary>
    /// 装载动态来源程序集
    /// </summary>
    /// <param name="directory">动态来源目录</param>
    /// <returns>动态程序集</returns>
    private static Assembly LoadDynamicSource(string directory)
    {
        var fileName = FurionTestPluginCompiler.Compile(directory, "dynamic-source", ["snippets/**"]);
        var assemblyPath = Path.Combine(directory, fileName);
        return new FurionPluginLoadContext("dynamic-source", assemblyPath).LoadFromAssemblyPath(assemblyPath);
    }

    /// <summary>
    /// 创建含动态来源源码的临时目录
    /// </summary>
    /// <returns>目录路径</returns>
    private static string CreateDynamicSourceDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var snippets = Path.Combine(directory, "snippets");
        Directory.CreateDirectory(snippets);
        File.WriteAllText(Path.Combine(snippets, "DynamicSource.cs"), DynamicSource);
        return directory;
    }

    /// <summary>
    /// 动态来源源码，仅一个事件处理器参与者
    /// </summary>
    private const string DynamicSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Furion;

        public sealed class DynamicHandler : IFurionEventHandler<FurionPluginInstalledEvent>
        {
            public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
        }
        """;

    /// <summary>
    /// 装载失败事件在登记锁外发布
    /// </summary>
    /// <remarks>
    /// 失败事件在中枢锁之外发布。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterSource_FailureEvent_PublishedOutsideHubLock(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var hub = new FurionDiscoveryHub(bus, null);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.f28.ok", _ => new RecordingHandle(static _ => { }), manifestTypeNames: [typeof(LayeredAllFacesType).FullName!]));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("probe.f28.fail", static _ => throw new InvalidOperationException("boom"), contractType: typeof(IDisposable)));
        var source = FurionDiscoverySource.FromPluginAssembly("f28-plugin", typeof(FurionDiscoveryHubTests).Assembly);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var guard = 0;

        using var subscription = bus.Subscribe<FurionDiscoveryFailedEvent>(async (_, handlerToken) =>
        {
            if (Interlocked.CompareExchange(ref guard, 1, 0) != 0)
            {
                return;
            }

            var nested = Task.Run(async () => await hub.RegisterSourceAsync(source), handlerToken);
            try
            {
                await nested.WaitAsync(TimeSpan.FromSeconds(3), handlerToken);
                entered.SetResult();
            }
            catch (TimeoutException)
            {
                blocked.TrySetResult();
            }
        });

        var registration = await hub.RegisterSourceAsync(source);

        await Assert.That(registration.Registered).IsTrue();
        await Assert.That(registration.Failed > 0).IsTrue();

        await Task.WhenAny(entered.Task, blocked.Task).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        await Assert.That(entered.Task).IsCompleted().Because("The load-failure event was published while holding the registration lock, so the handler cannot enter the hub on another thread.");
        await Assert.That(blocked.Task).IsNotCompleted();

        registration.Dispose();
    }

    /// <summary>
    /// 构造函数阻塞到测试放行的标记特性
    /// </summary>
    /// <remarks>
    /// 构造函数等待静态放行信号。
    /// 用例按构造次数断言匹配期没有实例化特性。
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    private sealed class HangingMarkerAttribute : Attribute
    {
        /// <summary>
        /// 构造放行信号
        /// </summary>
        private static readonly ManualResetEventSlim s_release = new(false);

        /// <summary>
        /// 已执行构造次数
        /// </summary>
        private static int s_constructorCalls;

        /// <summary>
        /// 初始化标记特性并等待测试放行
        /// </summary>
        public HangingMarkerAttribute()
        {
            Interlocked.Increment(ref s_constructorCalls);
            _ = s_release.Wait(TimeSpan.FromSeconds(30));
        }

        /// <summary>
        /// 已执行构造次数
        /// </summary>
        public static int ConstructorCalls => Volatile.Read(ref s_constructorCalls);

        /// <summary>
        /// 放行构造
        /// </summary>
        public static void ReleaseConstructor() => s_release.Set();
    }

    /// <summary>
    /// 贴了挂死构造特性的类型
    /// </summary>
    [HangingMarker]
    private sealed class HangingAttributeTarget;

    /// <summary>
    /// 记录退役缘由的发现装载句柄
    /// </summary>
    /// <remarks>
    /// 退役释放时把退役缘由传给构造传入的动作。
    /// 供测试断言中枢释放时给出的退役缘由。
    /// </remarks>
    /// <param name="release">释放时要执行的动作，入参为退役缘由</param>
    private sealed class RecordingHandle(Action<FurionDiscoveryRetireReason> release) : IFurionDiscoveryLoadHandle
    {
        /// <inheritdoc />
        public void Release(FurionDiscoveryRetireReason reason) => release(reason);
    }

    /// <summary>
    /// 多面匹配用的空契约接口
    /// </summary>
    /// <remarks>
    /// 契约指插件与大脑之间约定的接口。
    /// 声明可同时按清单、标记特性、契约三个维度挑类型。
    /// </remarks>
    private interface ILayeredContract;

    /// <summary>
    /// 多面匹配用的标记特性
    /// </summary>
    /// <remarks>
    /// 同一类只贴一次，继承不生效。
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    private sealed class LayeredMarkerAttribute : Attribute;

    /// <summary>
    /// 三个匹配面都具备的类
    /// </summary>
    /// <remarks>
    /// 贴标记并实现契约，同时被写进声明的清单。
    /// 命中优先级最高的清单面。
    /// </remarks>
    [LayeredMarker]
    private sealed class LayeredAllFacesType : ILayeredContract;

    /// <summary>
    /// 以标记面命中的类
    /// </summary>
    /// <remarks>
    /// 贴标记并实现契约，但不写进清单。
    /// 命中优先级次于清单的标记面。
    /// </remarks>
    [LayeredMarker]
    private sealed class LayeredAttributeType : ILayeredContract;

    /// <summary>
    /// 只按契约面命中的类
    /// </summary>
    /// <remarks>
    /// 只实现契约，不贴标记也不写进清单。
    /// 命中优先级最低的契约面。
    /// </remarks>
    private sealed class LayeredContractType : ILayeredContract;

    /// <summary>
    /// 把日志消息收进列表的内存日志记录器
    /// </summary>
    /// <remarks>
    /// 所有日志都追加到公开的 Messages 列表。
    /// 供断言检查中枢是否记录了装载失败等消息。
    /// </remarks>
    private sealed class HubRecordingLogger : ILogger<FurionDiscoveryHub>
    {
        /// <summary>
        /// 已记录消息
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
