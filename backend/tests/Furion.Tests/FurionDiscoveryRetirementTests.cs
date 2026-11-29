// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 自动发现退役与撤销的测试用例
/// </summary>
/// <remarks>
/// 退役指来源下线，撤销指登记回滚，两者都会清理这个插件的发现记录。
/// 覆盖退役缘由、中枢换装与失败路径、声明装配失败与缺省回退。
/// </remarks>
public sealed class FurionDiscoveryRetirementTests
{
    /// <summary>
    /// 来源枚举失败即拒绝登记并写观测账
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SourceEnumerationFailure_RejectsSourceAndRecordsFailure(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var logger = new HubRecordingLogger();
        var hub = new FurionDiscoveryHub(store: store, logger: logger);
        var source = TestHelpers.DiscoverySource("unreadable-plugin", "artifact", new UnreadableAssembly(), "hash-1");

        var registration = await hub.RegisterSourceAsync(source);

        await Assert.That(registration.Registered).IsFalse();
        await Assert.That(registration.Failed).IsEqualTo(1);
        await Assert.That(hub.GetSources("unreadable-plugin")).IsEmpty();
        await Assert.That(logger.Messages).Contains(message => message.Contains("failed to enumerate types", StringComparison.Ordinal));
        var record = (await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "unreadable-plugin", limit: 4096), cancellationToken)).HasSingleItem())!;
        await Assert.That(record.Status).IsEqualTo(FurionDiscoveryStatus.Failed);
        await Assert.That(record.FailureCode).IsEqualTo(FurionDefaults.DiscoveryDeclarationFailedCode);
        await Assert.That(record.DeclarationKind).IsEqualTo(FurionDiscoveryDeclarationKind.Native);
        await Assert.That(record.ImplementationTypeName).IsEqualTo(source.SourceId);
    }

    /// <summary>
    /// 卸载注销最后一个来源时清空这个插件观测记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unregister_LastSource_RemovesPluginObservations(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var hub = new FurionDiscoveryHub(store: store);
        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("cleanup-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));
        await store.WriteAsync(new FurionDiscoveryRecord("cleanup-plugin", "family", null, "Impl", "Asm", FurionDiscoveryDeclarationKind.Native, FurionDiscoveryStatus.Active, null, DateTimeOffset.UtcNow), cancellationToken);
        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "cleanup-plugin", limit: 4096), cancellationToken)).IsNotEmpty();

        registration.Release(FurionDiscoveryRetireReason.Uninstalled);
        await hub.DrainDeferredRetirementsAsync(cancellationToken);

        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "cleanup-plugin", limit: 4096), cancellationToken)).IsEmpty();
        await Assert.That((await store.SummarizeAsync("cleanup-plugin", cancellationToken)).Total).IsEqualTo(0);
    }

    /// <summary>
    /// 注销其中一个来源时保留同插件其余观测记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unregister_OneOfMultipleSources_KeepsPluginObservations(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var hub = new FurionDiscoveryHub(store: store);
        var first = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("multi-plugin", "a", typeof(FurionDiscoveryRetirementTests).Assembly, "hash-a"));
        var second = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("multi-plugin", "b", typeof(FurionDiscoveryRetirementTests).Assembly, "hash-b"));
        await store.WriteAsync(new FurionDiscoveryRecord("multi-plugin", "family", null, "Impl", "Asm", FurionDiscoveryDeclarationKind.Native, FurionDiscoveryStatus.Active, null, DateTimeOffset.UtcNow), cancellationToken);

        first.Release(FurionDiscoveryRetireReason.Disabled);
        await hub.DrainDeferredRetirementsAsync(cancellationToken);

        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "multi-plugin", limit: 4096), cancellationToken)).IsNotEmpty();
        second.Release(FurionDiscoveryRetireReason.Uninstalled);
        await hub.DrainDeferredRetirementsAsync(cancellationToken);
        await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "multi-plugin", limit: 4096), cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 换装时新内容枚举失败即保留旧内容
    /// </summary>
    [Test]
    public async Task SourceEnumerationFailure_OnSwap_KeepsPreviousContent()
    {
        var hub = new FurionDiscoveryHub();
        var previous = TestHelpers.DiscoverySource("swap-plugin", "artifact", typeof(FurionDiscoveryRetirementTests).Assembly, "hash-1");
        using var first = await hub.RegisterSourceAsync(previous);
        await Assert.That(first.Registered).IsTrue();

        using var second = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("swap-plugin", "artifact", new UnreadableAssembly(), "hash-2"));

        await Assert.That(second.Registered).IsTrue();
        await Assert.That(second.Failed).IsEqualTo(1);
        await Assert.That((await Assert.That(hub.GetSources("swap-plugin")).HasSingleItem())!.Assembly).IsSameReferenceAs(previous.Assembly);
    }

    /// <summary>
    /// 单个撤销句柄释放失败不阻断其余句柄释放
    /// </summary>
    [Test]
    public async Task HandleReleaseThrows_RetirementContinuesAndWarns()
    {
        var released = new List<string>();
        var logger = new HubRecordingLogger();
        var hub = new FurionDiscoveryHub(logger: logger);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("retire.first", _ => new ThrowingHandle(), manifestTypeNames: [typeof(RetireFirstType).FullName!]));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("retire.second", _ => new RecordingHandle(() => released.Add("second")), manifestTypeNames: [typeof(RetireSecondType).FullName!]));
        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("retire-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));

        registration.Release(FurionDiscoveryRetireReason.Uninstalled);
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);

        await Assert.That(released).IsEquivalentTo(["second"], CollectionOrdering.Matching);
        await Assert.That(logger.Messages).Contains(message => message.Contains("Releasing a discovery load handle", StringComparison.Ordinal));
    }

    /// <summary>
    /// 装载句柄释放挂死时退役在限时后继续，不被插件回调无限阻塞
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HandleReleaseHangs_RetirementReturnsWithinGuardTimeout(CancellationToken cancellationToken)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logger = new HubRecordingLogger();
        var hub = new FurionDiscoveryHub(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                ShutdownTimeout = TimeSpan.FromSeconds(1),
            },
        }, logger: logger);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("retire.hang", _ => new HangingHandle(gate), manifestTypeNames: [typeof(RetireFirstType).FullName!]));
        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("hang-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));

        try
        {
            var retired = Task.Run(() => registration.Release(FurionDiscoveryRetireReason.Uninstalled), cancellationToken);
            await retired.WaitAsync(TimeSpan.FromSeconds(8), cancellationToken);
            await hub.DrainDeferredRetirementsAsync(cancellationToken);
            await Assert.That(logger.Messages).Contains(message => message.Contains("Releasing a discovery load handle", StringComparison.Ordinal));
        }
        finally
        {
            gate.TrySetResult();
        }
    }

    /// <summary>
    /// 注销不等待装载句柄释放，调用线程立即返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unregister_DoesNotBlockCallingThreadWhileReleaseHangs(CancellationToken cancellationToken)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hub = new FurionDiscoveryHub(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                ShutdownTimeout = TimeSpan.FromSeconds(1),
            },
        });
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("retire.nonblocking", _ => new HangingHandle(gate), manifestTypeNames: [typeof(RetireFirstType).FullName!]));
        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("nonblocking-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));
        try
        {
            var started = Stopwatch.GetTimestamp();
            registration.Release(FurionDiscoveryRetireReason.Uninstalled);
            var elapsed = Stopwatch.GetElapsedTime(started);

            await Assert.That(elapsed < TimeSpan.FromMilliseconds(300)).IsTrue()
                .Because("unregister must not wait for the load handle release; the release belongs on the background continuation.");
        }
        finally
        {
            gate.TrySetResult();
        }

        await hub.DrainDeferredRetirementsAsync(cancellationToken);
    }

    /// <summary>
    /// 单个卸载回调抛异常不阻断其余回调
    /// </summary>
    [Test]
    public async Task UnloadCallbackThrows_RetirementContinuesAndWarns()
    {
        var unloaded = new List<string>();
        var logger = new HubRecordingLogger();
        var hub = new FurionDiscoveryHub(logger: logger);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("unload.first", _ => null, manifestTypeNames: [typeof(RetireFirstType).FullName!], unload: (_, _) => throw new InvalidOperationException("unload failed")));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("unload.second", _ => null, manifestTypeNames: [typeof(RetireSecondType).FullName!], unload: (source, reason) => unloaded.Add(source.SourceId + ":" + reason)));
        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("unload-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));

        registration.Release(FurionDiscoveryRetireReason.Disabled);
        await hub.DrainDeferredRetirementsAsync(CancellationToken.None);

        await Assert.That(unloaded).IsEquivalentTo(["unload-plugin:Disabled"], CollectionOrdering.Matching);
        await Assert.That(logger.Messages).Contains(message => message.Contains("unload callback", StringComparison.Ordinal));
    }

    /// <summary>
    /// 观察命名投影失败回退到声明名并记警告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NamingProjectionThrows_FallsBackToDeclarationName(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var logger = new HubRecordingLogger();
        var hub = new FurionDiscoveryHub(store: store, logger: logger);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("naming.probe", _ => null, manifestTypeNames: [typeof(RetireFirstType).FullName!], naming: _ => throw new InvalidOperationException("naming failed")));

        using var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("naming-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));

        var record = (await Assert.That(await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "naming-plugin", limit: 4096), cancellationToken)).HasSingleItem())!;
        await Assert.That(record.Family).IsEqualTo("naming.probe");
        await Assert.That(record.Status).IsEqualTo(FurionDiscoveryStatus.Active);
        await Assert.That(logger.Messages).Contains(message => message.Contains("naming projection", StringComparison.Ordinal));
    }

    /// <summary>
    /// 失败广播抛异常只记警告且不阻断装载
    /// </summary>
    [Test]
    public async Task FailureBroadcastThrows_LogsWarningAndLoadContinues()
    {
        var loaded = 0;
        var logger = new HubRecordingLogger();
        var hub = new FurionDiscoveryHub(new ThrowingEventBus(), logger: logger);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("broadcast.failing", _ => throw new InvalidOperationException("load failed"), manifestTypeNames: [typeof(RetireFirstType).FullName!]));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("broadcast.healthy", _ => { loaded++; return null; }, manifestTypeNames: [typeof(RetireSecondType).FullName!]));

        using var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("broadcast-plugin", typeof(FurionDiscoveryRetirementTests).Assembly));

        await Assert.That(loaded).IsEqualTo(1);
        await Assert.That(registration.Failed > 0).IsTrue();
        await Assert.That(logger.Messages).Contains(message => message.Contains("Publishing a discovery failure", StringComparison.Ordinal));
    }

    /// <summary>
    /// 换装把旧来源的生效记录转为被覆盖，契约类型名为空的记录跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SourceSwap_WithObservation_SupersedesRetiredRecords(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions { QueryResultLimit = 4096 });
        var hub = new FurionDiscoveryHub(store: store);
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("swap.manifest", _ => null, manifestTypeNames: [typeof(RetireFirstType).FullName!]));
        await hub.DeclareAsync(new FurionDiscoveryDeclaration("swap.contract", _ => null, contractType: typeof(IRetireContract)));
        using var first = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("swap-observed", "artifact", typeof(FurionDiscoveryRetirementTests).Assembly, "hash-1"));
        await Assert.That(first.Loaded > 1).IsTrue();

        using var second = await hub.RegisterSourceAsync(TestHelpers.DiscoverySource("swap-observed", "artifact", typeof(FurionDiscoveryRetirementTests).Assembly, "hash-2"));

        await Assert.That(second.Registered).IsTrue();
        var summary = await store.SummarizeAsync("swap-observed", cancellationToken);
        await Assert.That(summary.Superseded > 0).IsTrue();
        var records = await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "swap-observed", limit: 4096), cancellationToken);
        await Assert.That(records).Contains(record => record.Status is FurionDiscoveryStatus.Superseded && record.DeclarationKind is FurionDiscoveryDeclarationKind.Interface);
        await Assert.That(records).DoesNotContain(record => record.Status is FurionDiscoveryStatus.Superseded && record.DeclarationKind is FurionDiscoveryDeclarationKind.Manifest);
    }

    /// <summary>
    /// 发现声明清单里引用的占位类型一
    /// </summary>
    /// <remarks>
    /// 空类，只把全名写进声明清单。
    /// 与占位类型二搭配用来区分两条发现声明。
    /// </remarks>
    private sealed class RetireFirstType;

    /// <summary>
    /// 发现声明清单里引用的占位类型二
    /// </summary>
    /// <remarks>
    /// 空类，只把全名写进声明清单。
    /// 与占位类型一搭配用来区分两条发现声明。
    /// </remarks>
    private sealed class RetireSecondType;

    /// <summary>
    /// 声明按接口登记时引用的空契约
    /// </summary>
    /// <remarks>
    /// 契约指插件与大脑之间约定的接口，插件只认接口不认实现。
    /// 大脑指随宿主进程启动的插件运行时，所有插件都随宿主进程启动。
    /// 测试验证按接口登记时发现结果被标成接口类型。
    /// </remarks>
    private interface IRetireContract;

    /// <summary>
    /// 契约接口的空实现类
    /// </summary>
    /// <remarks>
    /// 空类，不写任何成员。
    /// </remarks>
    private sealed class RetireContractType : IRetireContract;

    /// <summary>
    /// 记录释放动作的发现装载句柄
    /// </summary>
    /// <remarks>
    /// 退役释放时执行构造传入的动作。
    /// 供断言检查中枢是否调用句柄以及调用顺序。
    /// </remarks>
    /// <param name="release">释放时要执行的动作</param>
    private sealed class RecordingHandle(Action release) : IFurionDiscoveryLoadHandle
    {
        /// <inheritdoc />
        public void Release(FurionDiscoveryRetireReason reason)
        {
            _ = reason;
            release();
        }
    }

    /// <summary>
    /// 释放时直接抛异常的装载句柄
    /// </summary>
    /// <remarks>
    /// Release 方法固定抛出异常。
    /// 验证一个句柄释放失败时其余句柄仍被释放。
    /// </remarks>
    private sealed class ThrowingHandle : IFurionDiscoveryLoadHandle
    {
        /// <inheritdoc />
        public void Release(FurionDiscoveryRetireReason reason)
        {
            _ = reason;
            throw new InvalidOperationException("release failed");
        }
    }

    /// <summary>
    /// 释放时阻塞到同步信号放行的装载句柄
    /// </summary>
    /// <remarks>
    /// Release 等待信号，自身等待有界，模拟插件撤销回调挂死。
    /// 验证退役限时到达后不再等待这个句柄。
    /// </remarks>
    /// <param name="gate">放行信号</param>
    private sealed class HangingHandle(TaskCompletionSource gate) : IFurionDiscoveryLoadHandle
    {
        /// <inheritdoc />
        public void Release(FurionDiscoveryRetireReason reason)
        {
            _ = reason;
            gate.Task.Wait(TimeSpan.FromSeconds(30));
        }
    }

    /// <summary>
    /// 模拟无法读取类型的程序集替身
    /// </summary>
    /// <remarks>
    /// GetTypes 直接抛异常，FullName 返回空。
    /// 模拟插件程序集无法枚举类型的失败路径。
    /// </remarks>
    private sealed class UnreadableAssembly : Assembly
    {
        /// <summary>
        /// 匿名程序集名
        /// </summary>
        private readonly AssemblyName _name = new();

        /// <inheritdoc />
        public override string? FullName => null;

        /// <inheritdoc />
        public override string Location => string.Empty;

        /// <inheritdoc />
        public override MethodInfo? EntryPoint => null;

        /// <inheritdoc />
        public override AssemblyName GetName() => _name;

        /// <inheritdoc />
        public override AssemblyName GetName(bool copiedName) => _name;

        /// <inheritdoc />
        public override Type[] GetTypes() => throw new InvalidOperationException("assembly is unreadable");
    }

    /// <summary>
    /// 发布事件时直接抛异常的事件总线替身
    /// </summary>
    /// <remarks>
    /// Subscribe 返回空句柄，发布方法固定抛异常。
    /// 验证发现失败广播抛异常时只记警告不阻断装载。
    /// </remarks>
    private sealed class ThrowingEventBus : TestEventBusBase
    {
        /// <inheritdoc />
        protected override IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler) => new NoopHandle();

        /// <inheritdoc />
        public override Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default) => throw new InvalidOperationException("event bus unavailable");

        /// <inheritdoc />
        public override Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default) => throw new InvalidOperationException("event bus unavailable");

        /// <summary>
        /// 什么都不做的释放句柄
        /// </summary>
        /// <remarks>
        /// Dispose 方法为空，订阅本身不产生可释放资源。
        /// </remarks>
        private sealed class NoopHandle : IDisposable
        {
            /// <inheritdoc />
            public void Dispose()
            {
            }
        }
    }

    /// <summary>
    /// 把日志消息收进列表的内存日志记录器
    /// </summary>
    /// <remarks>
    /// 所有日志都追加到公开的 Messages 列表。
    /// 供断言检查中枢是否记录了指定警告。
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
