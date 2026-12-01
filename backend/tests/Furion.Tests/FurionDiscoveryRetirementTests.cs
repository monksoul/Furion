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
    /// 验证来源枚举失败时拒绝登记并写观测账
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
    /// 验证注销最后一个来源时清空插件观测记录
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
    /// 验证注销一个来源时保留其余来源的观测记录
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
    /// 验证换装时新内容枚举失败仍保留旧来源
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
    /// 验证撤销句柄释放失败不阻断其余句柄释放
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
    /// 验证装载句柄释放挂死时退役按限时返回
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
                ShutdownTimeout = TimeSpan.FromSeconds(1)
            }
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
    /// 验证注销不等待装载句柄释放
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
                ShutdownTimeout = TimeSpan.FromSeconds(1)
            }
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
    /// 验证卸载回调抛异常不阻断其余回调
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
    /// 验证命名投影失败时回退到声明名并记警告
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
    /// 验证失败广播抛异常时只记警告且不阻断装载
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
    /// 验证换装把旧来源接口记录转为被覆盖，清单记录跳过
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
    private sealed class RetireFirstType;

    /// <summary>
    /// 发现声明清单里引用的占位类型二
    /// </summary>
    private sealed class RetireSecondType;

    /// <summary>
    /// 声明按接口登记时引用的空契约
    /// </summary>
    private interface IRetireContract;

    /// <summary>
    /// 契约接口的空实现类
    /// </summary>
    private sealed class RetireContractType : IRetireContract;

    /// <summary>
    /// 记录释放动作的发现装载句柄
    /// </summary>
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
    /// 无法枚举类型的程序集替身
    /// </summary>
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
