// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 插件声明自动装配的测试集合
/// </summary>
/// <remarks>
/// 覆盖事件处理自动订阅、一个实例订阅多种事件与实例化失败隔离。
/// 还覆盖释放登记与静态计数复位，处理器假实现位于本测试程序集。
/// 新增处理器会改变订阅数。
/// </remarks>
public sealed class FurionPluginDeclarationBinderTests
{
    /// <summary>
    /// 验证事件处理自动订阅且多事件共享实例
    /// </summary>
    [Test]
    public async Task Wire_EventHandlers_SubscribesAllEventTypes()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();

        var registration = await Wire(services, bus, logger, "test-plugin");

        await Assert.That(registration.Scanned > 0).IsTrue();
        await Assert.That(registration.Loaded > 0).IsTrue();
        await Assert.That(registration.Failed > 0).IsTrue();
        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(3);
        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginDisabledEvent))).IsEqualTo(1);
    }

    /// <summary>
    /// 验证处理器实例化失败时跳过且不影响其他处理器订阅
    /// </summary>
    [Test]
    public async Task Wire_HandlerInstantiationFailure_SkipsAndContinues()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();

        var registration = await Wire(services, bus, logger, "broken-plugin");

        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(3);
        await Assert.That(registration.Failed > 0).IsTrue();
    }

    /// <summary>
    /// 验证适配器转发事件负载时保持实例不变
    /// </summary>
    /// <remarks>
    /// 处理器收到的是发布方传入的同一个负载实例。
    /// </remarks>
    [Test]
    public async Task EventHandlerContext_CarriesPayload()
    {
        var payload = new FurionPluginInstalledEvent("consumer", "1.0.0");
        WiringInstalledHandler.Received = null;
        var adapter = new FurionEventHandlerAdapter<FurionPluginInstalledEvent>(new WiringInstalledHandler());
        var handler = (Func<FurionPluginInstalledEvent, CancellationToken, Task>)adapter.CreateHandler();

        await handler(payload, CancellationToken.None);

        await Assert.That(WiringInstalledHandler.Received).IsSameReferenceAs(payload)
            .Because("the adapter must forward the published payload instance unchanged");
    }

    /// <summary>
    /// 验证适配器产出的委托来自普通方法而非动态方法
    /// </summary>
    /// <remarks>
    /// 动态方法不属于可回收装载上下文，会把插件程序集固定在内存里。
    /// 委托必须由适配器类型上的普通方法创建，卸载后装载上下文才能回收。
    /// </remarks>
    [Test]
    public async Task Adapter_CreateHandler_UsesOrdinaryMethod()
    {
        var adapter = new FurionEventHandlerAdapter<FurionPluginInstalledEvent>(new WiringInstalledHandler());

        var handler = (await Assert.That(adapter.CreateHandler()).IsAssignableTo<Func<FurionPluginInstalledEvent, CancellationToken, Task>>())!;

        await Assert.That(handler.Method.DeclaringType).IsNotNull();
        await Assert.That(handler.Method.DeclaringType).IsEqualTo(typeof(FurionEventHandlerAdapter<FurionPluginInstalledEvent>));
    }

    /// <summary>
    /// 验证自动订阅把处理器归属登记到插件程序集
    /// </summary>
    /// <remarks>
    /// 处理器经适配器转成委托后，委托本身的声明类型不在插件程序集里。
    /// 归属必须由装载器显式给出，否则卸载残留诊断读不到这条订阅。
    /// </remarks>
    [Test]
    public async Task Wire_EventHandlers_AttributeSubscriptionsToPluginAssembly()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();
        var pluginAssembly = typeof(FurionPluginDeclarationBinderTests).Assembly;

        await Wire(services, bus, logger, "test-plugin");

        await Assert.That(bus.CountPluginSubscriptions("test-plugin") > 0).IsTrue();
        await Assert.That(bus.CountPluginSubscriptions("test-plugin", assembly => assembly != pluginAssembly)).IsEqualTo(0);
    }

    /// <summary>
    /// 验证可异步释放的处理器随插件资源释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Load_AsyncDisposableHandler_RegisteredIntoPluginResources(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();
        var resources = new FurionPluginResourceLedger(NullLogger<FurionPluginResourceLedger>.Instance, TimeSpan.FromSeconds(5), "test-plugin", TimeProvider.System);
        var declaration = FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, logger, id => id == "test-plugin" ? resources : null);
        var source = new FurionDiscoverySource("disposable-source", "test-plugin", typeof(FurionPluginDeclarationBinderTests).Assembly, "fingerprint");

        WiringAsyncDisposableHandler.DisposeCount = 0;
        var matches = declaration.Match(source, typeof(WiringAsyncDisposableHandler));
        var handle = declaration.Load(matches[0]);

        await Assert.That(handle).IsNotNull();
        await Assert.That(WiringAsyncDisposableHandler.DisposeCount).IsEqualTo(0);

        await resources.DisposeAllAsync(cancellationToken);

        await Assert.That(WiringAsyncDisposableHandler.DisposeCount).IsEqualTo(1);
        handle!.Release(FurionDiscoveryRetireReason.Uninstalled);
        await Assert.That(WiringAsyncDisposableHandler.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证仅同步释放的处理器随插件资源释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Load_DisposableHandler_ReleasedWithResources(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();
        var resources = new FurionPluginResourceLedger(NullLogger<FurionPluginResourceLedger>.Instance, TimeSpan.FromSeconds(5), "test-plugin", TimeProvider.System);
        var declaration = FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, logger, id => id == "test-plugin" ? resources : null);
        var source = new FurionDiscoverySource("disposable-source", "test-plugin", typeof(FurionPluginDeclarationBinderTests).Assembly, "fingerprint");

        WiringDisposableHandler.DisposeCount = 0;
        var matches = declaration.Match(source, typeof(WiringDisposableHandler));
        var handle = declaration.Load(matches[0]);

        await Assert.That(handle).IsNotNull();

        await resources.DisposeAllAsync(cancellationToken);

        await Assert.That(WiringDisposableHandler.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证声明工厂参数为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Wire_InvalidArguments_Throw()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();

        var exception = (await Assert.That(() => FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(null!, bus, logger)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("services");
        var exception2 = (await Assert.That(() => FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, null!, logger)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("eventBus");
        var exception3 = (await Assert.That(() => FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证声明先登记再登记来源时来源内处理器被订阅
    /// </summary>
    [Test]
    public async Task Declaration_RegisteredBeforeAnySource_SubscribesHandlers()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var logger = new RecordingLogger();
        var hub = new FurionDiscoveryHub(bus);
        var declaration = FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, logger);

        await hub.DeclareAsync(declaration);

        var registration = await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("late-plugin", typeof(FurionPluginDeclarationBinderTests).Assembly));

        await Assert.That(registration.Loaded > 0).IsTrue().Because("the declaration must be registered before the source so the source handlers are subscribed.");
        await Assert.That(registration.Failed > 0).IsTrue();
        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginInstalledEvent))).IsEqualTo(3);
        await Assert.That(bus.SubscriptionCount(typeof(FurionPluginDisabledEvent))).IsEqualTo(1);
    }

    /// <summary>
    /// 验证声明锁被占用时按启动限时拒绝登记
    /// </summary>
    /// <remarks>
    /// 闸门等待时长取自插件宿主选项的启动限时，不用固定值。
    /// </remarks>
    [Test]
    public async Task DeclareAsync_GateBusy_UsesConfiguredStartupTimeout()
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                StartupTimeout = TimeSpan.FromMilliseconds(150)
            }
        };
        var hub = new FurionDiscoveryHub(bus, null, NullLogger<FurionDiscoveryHub>.Instance, TimeProvider.System, options);
        var entered = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        var holder = new FurionDiscoveryDeclaration("gate.holder", _ =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(30));
            return null;
        }, attributeType: typeof(GateHolderAttribute));

        await hub.DeclareAsync(holder);
        var registration = Task.Run(() => hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("gate-holder", typeof(FurionPluginDeclarationBinderTests).Assembly)));
        await Assert.That(entered.Wait(TimeSpan.FromSeconds(10))).IsTrue().Because("the holder declaration must enter its load callback before the gate is contended.");

        var started = Stopwatch.GetTimestamp();
        var exception = (await Assert.That(async () => await hub.DeclareAsync(new FurionDiscoveryDeclaration("gate.waiter", _ => null, attributeType: typeof(GateHolderAttribute)))).ThrowsExactly<TimeoutException>())!;
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(elapsed < TimeSpan.FromSeconds(3)).IsTrue().Because($"the declaration gate wait must use the configured startup timeout, but waited {elapsed.TotalSeconds:0.##}s.");
        await Assert.That(exception.Message).Contains(options.PluginHost.StartupTimeout.ToString());

        release.Set();
        var registration2 = await registration.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(registration2.Registered).IsTrue();
    }

    /// <summary>
    /// 按发现中枢装配测试程序集内的事件处理声明
    /// </summary>
    /// <param name="services">根服务提供器</param>
    /// <param name="bus">事件总线</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>来源登记句柄</returns>
    private static async Task<FurionDiscoverySourceRegistration> Wire(IServiceProvider services, IFurionEventBus bus, ILogger logger, string pluginId)
    {
        var hub = new FurionDiscoveryHub(bus);
        await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(services, bus, logger));
        return await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly(pluginId, typeof(FurionPluginDeclarationBinderTests).Assembly));
    }

    /// <summary>
    /// 插件安装事件的空处理器假实现
    /// </summary>
    /// <remarks>
    /// 处理直接返回，不做任何事。
    /// 测试用它验证插件程序集里的事件处理器被自动发现并订阅。
    /// </remarks>
    private sealed class WiringInstalledHandler : IFurionEventHandler<FurionPluginInstalledEvent>
    {
        /// <summary>
        /// 最近一次收到的负载
        /// </summary>
        public static FurionPluginInstalledEvent? Received { get; set; }

        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken)
        {
            Received = context.Payload;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 同时处理两种事件的多接口处理器假实现
    /// </summary>
    /// <remarks>
    /// 同一个类实现安装事件与禁用事件两个处理器接口。
    /// 测试用它验证一个实例同时订阅多种事件，且两类各计一次订阅。
    /// </remarks>
    private sealed class WiringMultiHandler : IFurionEventHandler<FurionPluginInstalledEvent>, IFurionEventHandler<FurionPluginDisabledEvent>
    {
        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<FurionPluginDisabledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 构造函数直接抛异常的故障处理器假实现
    /// </summary>
    /// <remarks>
    /// 构造函数固定抛 <see cref="InvalidOperationException" />，模拟处理器实例化失败。
    /// 测试用它验证装配时跳过这个坏处理器，其他处理器照常订阅。
    /// </remarks>
    private sealed class WiringBrokenHandler : IFurionEventHandler<FurionPluginInstalledEvent>
    {
        /// <summary>
        /// 初始化即抛错
        /// </summary>
        public WiringBrokenHandler() => throw new InvalidOperationException("broken");

        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 可释放处理器测试事件
    /// </summary>
    /// <remarks>
    /// 空事件类型，没有成员，只给两个可释放处理器提供泛型参数，测试不发布它。
    /// </remarks>
    public sealed class WiringDisposableEvent;

    /// <summary>
    /// 实现异步释放的事件处理器假实现
    /// </summary>
    /// <remarks>
    /// 释放时把静态释放次数加一。
    /// 测试用它验证处理器登记进插件资源台账并随资源异步释放。
    /// </remarks>
    private sealed class WiringAsyncDisposableHandler : IFurionEventHandler<WiringDisposableEvent>, IAsyncDisposable
    {
        /// <summary>
        /// 释放次数
        /// </summary>
        public static int DisposeCount;

        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<WiringDisposableEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 只实现同步释放的事件处理器假实现
    /// </summary>
    /// <remarks>
    /// 释放时把静态释放次数加一。
    /// 测试用它验证只支持同步释放的处理器同样随插件资源释放。
    /// </remarks>
    private sealed class WiringDisposableHandler : IFurionEventHandler<WiringDisposableEvent>, IDisposable
    {
        /// <summary>
        /// 释放次数
        /// </summary>
        public static int DisposeCount;

        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<WiringDisposableEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public void Dispose() => DisposeCount++;
    }

    /// <summary>
    /// 声明闸门占用测试用的标记特性
    /// </summary>
    private sealed class GateHolderAttribute : Attribute;

    /// <summary>
    /// 声明闸门占用测试用的标记类型
    /// </summary>
    [GateHolder]
    private sealed class GateHolderTarget;

    /// <summary>
    /// 只收集警告日志的假日志记录器
    /// </summary>
    /// <remarks>
    /// 始终判定为启用，只记录警告级消息。
    /// 测试用它观察装配时记录了哪些警告。
    /// </remarks>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 警告消息
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
