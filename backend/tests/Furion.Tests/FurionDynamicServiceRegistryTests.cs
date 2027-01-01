// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.DependencyInjection;
using Furion.Plugins.Registry;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 插件运行时动态服务注册表测试
/// </summary>
/// <remarks>
/// 插件注册的服务只在本插件自己的容器里可见。
/// 宿主经桥接入口解析，一次拿到全部插件的注册。
/// 覆盖注册即时生效、按归属隔离、受限构造器桥接、宿主桥接面与卸载移除。
/// </remarks>
public sealed class FurionDynamicServiceRegistryTests
{
    /// <summary>
    /// 验证构造与注册接口对参数为空、空白时抛出并报出参数名
    /// </summary>
    [Test]
    public async Task InvalidArguments_Throw()
    {
        var root = new ServiceCollection().BuildServiceProvider();

        var exception = (await Assert.That(() => { new FurionDynamicServiceRegistry(null!); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("root");
        var registry = new FurionDynamicServiceRegistry(root);
        var exception2 = (await Assert.That(() => registry.Register(" ", ServiceDescriptor.Singleton(new object()))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("pluginId");
        var exception3 = (await Assert.That(() => registry.Register("demo", (ServiceDescriptor)null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("descriptor");
        var exception4 = (await Assert.That(() => registry.RemovePlugin(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("pluginId");
        var exception5 = (await Assert.That(() => registry.GetService(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("serviceType");
    }

    /// <summary>
    /// 验证单例激活在解析线程内联完成，不跳到线程池
    /// </summary>
    [Test]
    public async Task SingletonActivation_RunsOnResolvingThread()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("thread-probe", ServiceDescriptor.Singleton<ThreadProbe, ThreadProbe>());
        var expected = Environment.CurrentManagedThreadId;

        var probe = registry.GetPluginProvider("thread-probe").GetRequiredService<ThreadProbe>();

        await Assert.That(probe.CreatedOnThreadId).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证插件单例在根激活期不能从根容器捕获宿主作用域服务
    /// </summary>
    [Test]
    public async Task RootActivation_HostScopedDependency_IsBlocked()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<HostScopedDependency>();
        var root = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("demo", ServiceDescriptor.Singleton<ISingletonConsumer, SingletonConsumer>());

        var exception = (await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<ISingletonConsumer>()).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
    }

    /// <summary>
    /// 验证注册表在并发读写下不抛集合被修改异常
    /// </summary>
    /// <remarks>
    /// 查找归属与登记、注销同时进行。
    /// </remarks>
    [Test]
    public async Task FindSingletonHostScopedOwner_ConcurrentRegistration_DoesNotThrow()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<HostScopedDependency>();
        var root = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("demo", ServiceDescriptor.Singleton<ISingletonConsumer, SingletonConsumer>());

        var failures = new ConcurrentBag<Exception>();
        var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var writer = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var descriptor = ServiceDescriptor.Singleton<ISingletonConsumer, SingletonConsumer>();
                    registry.Register("demo", descriptor);
                    registry.Unregister("demo", descriptor);
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                    return;
                }
            }
        });

        var reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    _ = registry.FindSingletonHostScopedOwner(typeof(ISingletonConsumer));
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                    return;
                }
            }
        });

        await Task.WhenAll(writer, reader);
        await Assert.That(failures).IsEmpty();
    }

    /// <summary>
    /// 验证请求宿主作用域生效时插件作用域服务取到同一宿主实例
    /// </summary>
    [Test]
    public async Task RequestHostScope_PluginScopedHostDependency_UsesRequestProvider()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<ILoggerFactory>(_ => new LoggerFactory());
        var root = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("demo", ServiceDescriptor.Scoped<IScopedConsumer, ScopedConsumer>());

        using var requestScope = root.CreateScope();
        using (registry.BeginRequestHostScope(new FurionRequestHostHandle(requestScope.ServiceProvider)))
        using (var pluginScope = registry.CreatePluginScope("demo"))
        {
            var consumer = (ScopedConsumer)pluginScope.ServiceProvider.GetRequiredService<IScopedConsumer>();
            await Assert.That(consumer.LoggerFactory).IsSameReferenceAs(requestScope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        }
    }

    /// <summary>
    /// 验证插件在请求外自建作用域时不捕获宿主作用域服务
    /// </summary>
    [Test]
    public async Task PluginCreatedScope_OutsideRequest_DoesNotCaptureHostScoped()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<ILoggerFactory>(_ => new LoggerFactory());
        var root = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("demo", ServiceDescriptor.Scoped<IScopedConsumer, ScopedConsumer>());

        using var pluginScope = registry.CreatePluginScope("demo");

        var exception = (await Assert.That(() => pluginScope.ServiceProvider.GetRequiredService<IScopedConsumer>())
            .ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode)
            .Because("a plugin-created scope outside a request must not fall back to host scoped services; the resolution fails in a controlled way instead of capturing a captive instance.");
    }

    /// <summary>
    /// 验证请求路径解析多归属服务时与单例路径同样报歧义
    /// </summary>
    [Test]
    public async Task RequestResolution_MultipleOwners_ThrowsLikeSingletonPath()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("owner-a", ServiceDescriptor.Singleton<ISharedRequestProbe, SharedRequestProbe>());
        registry.Register("owner-b", ServiceDescriptor.Singleton<ISharedRequestProbe, SharedRequestProbe>());
        using var scope = registry.CreateScope();

        var requestException = (await Assert.That(() => scope.ServiceProvider.GetService(typeof(ISharedRequestProbe)))
            .ThrowsExactly<FurionPluginOperationException>())!;
        var singletonException = (await Assert.That(() => registry.GetService(typeof(ISharedRequestProbe)))
            .ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(requestException.Code).IsEqualTo(singletonException.Code)
            .Because("the request bridge must surface ambiguity with the same error code as the singleton bridge.");
        await Assert.That(requestException.Code).IsEqualTo(FurionDefaults.PluginCrossPluginAmbiguousCode);
    }

    /// <summary>
    /// 验证请求路径键控解析的 null key 回退到非键控服务
    /// </summary>
    [Test]
    public async Task ResolveRequestKeyedService_NullKey_FallsBackToUnkeyed()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("owner-a", ServiceDescriptor.Scoped<IUnkeyedRequestProbe, UnkeyedRequestProbe>());
        using var scope = registry.CreateScope();
        var keyed = (IKeyedServiceProvider)scope.ServiceProvider;

        var resolved = keyed.GetKeyedService(typeof(IUnkeyedRequestProbe), null);
        var required = keyed.GetRequiredKeyedService(typeof(IUnkeyedRequestProbe), null);

        await Assert.That(resolved).IsTypeOf<UnkeyedRequestProbe>();
        await Assert.That(required).IsSameReferenceAs(resolved);
    }

    /// <summary>
    /// 验证请求作用域释放后句柄不再持有宿主服务提供器
    /// </summary>
    /// <remarks>
    /// 释放前句柄返回请求作用域的服务提供器，释放后返回空。
    /// </remarks>
    [Test]
    public async Task Dispose_ClearsRequestHostProvider()
    {
        var hostServices = new ServiceCollection();
        var root = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var requestScope = root.CreateScope();
        var dynamicScope = new FurionDynamicScope(registry, requestScope.ServiceProvider);

        await Assert.That(dynamicScope.HostHandle).IsNotNull();
        await Assert.That(dynamicScope.HostHandle!.Services).IsSameReferenceAs(requestScope.ServiceProvider);

        await dynamicScope.DisposeAsync();

        await Assert.That(dynamicScope.HostHandle!.Services).IsNull();
    }

    /// <summary>
    /// 验证隔离插件时移除登记但不释放容器与实例
    /// </summary>
    [Test]
    public async Task Quarantine_RemovesRegistrationsWithoutDisposingContainer()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var probe = new DisposableProbe();
        registry.Register("demo", ServiceDescriptor.Singleton(_ => probe));
        await Assert.That(registry.GetPluginProvider("demo").GetRequiredService<DisposableProbe>()).IsSameReferenceAs(probe);

        await Assert.That(registry.Quarantine("demo")).IsTrue();

        await Assert.That(registry.CountPlugin("demo")).IsEqualTo(0);
        await Assert.That(registry.GetPluginService("demo", typeof(DisposableProbe))).IsNull();
        await Assert.That(probe.IsDisposed).IsFalse();

        var secondProbe = new DisposableProbe();
        registry.Register("demo", ServiceDescriptor.Singleton(_ => secondProbe));
        await Assert.That(registry.GetPluginProvider("demo").GetRequiredService<DisposableProbe>()).IsSameReferenceAs(secondProbe);
        await Assert.That(registry.Quarantine("demo")).IsTrue();
        await Assert.That(probe.IsDisposed).IsTrue();
        await Assert.That(secondProbe.IsDisposed).IsFalse();

        _ = registry.RemovePlugin("demo");
        await Assert.That(secondProbe.IsDisposed).IsTrue();
    }

    /// <summary>
    /// 验证隔离容器按代际释放且不影响新代际
    /// </summary>
    [Test]
    public async Task QuarantineAndReleaseByGeneration_KeepsNewProvider()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var oldProbe = new DisposableProbe();
        registry.Register("demo", ServiceDescriptor.Singleton(_ => oldProbe));
        _ = registry.GetPluginProvider("demo").GetRequiredService<DisposableProbe>();

        var quarantined = registry.QuarantineAndCapture("demo");
        await Assert.That(quarantined).IsNotNull();

        var newProbe = new DisposableProbe();
        registry.Register("demo", ServiceDescriptor.Singleton(_ => newProbe));
        await Assert.That(registry.GetPluginProvider("demo").GetRequiredService<DisposableProbe>()).IsSameReferenceAs(newProbe);
        await Assert.That(oldProbe.IsDisposed).IsFalse();

        await Assert.That(registry.TryReleaseQuarantinedProvider("demo", quarantined!)).IsTrue();
        await Assert.That(oldProbe.IsDisposed).IsTrue();
        await Assert.That(newProbe.IsDisposed).IsFalse();
        await Assert.That(registry.GetPluginProvider("demo").GetRequiredService<DisposableProbe>()).IsSameReferenceAs(newProbe);
        await Assert.That(registry.TryReleaseQuarantinedProvider("demo", quarantined!)).IsFalse();
    }

    /// <summary>
    /// 验证卸载后迟到解析不会为零注册插件重建自有容器
    /// </summary>
    [Test]
    public async Task GetPluginProvider_AfterRemove_DoesNotRebuildEmptyContainer()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("demo", ServiceDescriptor.Singleton(typeof(string), "demo-value"));
        await Assert.That(registry.CountPlugin("demo")).IsEqualTo(1);

        await Assert.That(registry.RemovePlugin("demo")).IsTrue();

        await Assert.That(registry.GetPluginProvider("demo")).IsNotNull();
        await Assert.That(registry.CountPlugin("demo")).IsEqualTo(0);
    }

    /// <summary>
    /// 验证插件自有容器按需构建且不影响宿主侧动态解析
    /// </summary>
    /// <remarks>
    /// 每个插件的装载只构建自有容器，宿主侧解析仍能取到最后一个登记的所有者。
    /// </remarks>
    [Test]
    public async Task GetPluginProvider_BuildsOwnContainersWithoutDisturbingDynamicResolution()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        for (var index = 0; index < 8; index++)
        {
            var pluginId = "plugin-" + index;
            registry.Register(pluginId, ServiceDescriptor.Singleton(typeof(string), pluginId));
            await Assert.That(registry.GetPluginProvider(pluginId)).IsNotNull();
        }

        await Assert.That(registry.GetDynamicService(typeof(string))).IsEqualTo("plugin-7");
        await Assert.That(registry.GetPluginProvider("plugin-9").GetService(typeof(string))).IsNull();
    }

    /// <summary>
    /// 验证并发登记与注销后归属索引与自有容器计数保持一致
    /// </summary>
    /// <remarks>
    /// 并发登记与移除后不得残留归属，也不得漏摘。
    /// </remarks>
    [Test]
    public async Task ConcurrentRegisterAndRemove_KeepsOwnershipIndexConsistent()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        const int Workers = 8;
        const int Rounds = 250;
        var failures = 0;
        var workers = Enumerable.Range(0, Workers).Select(worker => Task.Run(() =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                var pluginId = $"plugin-{worker}-{round}";
                registry.Register(pluginId, ServiceDescriptor.Singleton(typeof(string), pluginId));
                if (registry.GetDynamicService(typeof(string)) is null || registry.FindOwner(typeof(string)) is null)
                {
                    Interlocked.Increment(ref failures);
                }

                if (!registry.RemovePlugin(pluginId) || registry.CountPlugin(pluginId) != 0)
                {
                    Interlocked.Increment(ref failures);
                }
            }
        })).ToArray();

        await Task.WhenAll(workers);
        await Assert.That(failures).IsEqualTo(0);
        await Assert.That(registry.GetDynamicService(typeof(string))).IsNull();
        await Assert.That(registry.FindOwner(typeof(string))).IsNull();
    }

    /// <summary>
    /// 验证请求作用域释放不借用插件停机长限时
    /// </summary>
    [Test]
    public async Task DisposeRequestScopes_HangingScope_IsBoundedByRequestBudget()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var options = new FurionOptions();
        options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(30);
        var registry = new FurionDynamicServiceRegistry(root, options: options);
        using var release = new ManualResetEventSlim();
        var scopes = new ConcurrentDictionary<string, Lazy<IServiceScope>>(StringComparer.Ordinal)
        {
            ["demo"] = new(() => new BlockingScope(release))
        };

        var started = Stopwatch.StartNew();
        try
        {
            registry.DisposeRequestScopes(scopes);
        }
        finally
        {
            started.Stop();
            release.Set();
        }

        await Assert.That(started.Elapsed < TimeSpan.FromSeconds(6)).IsTrue().Because($"request scope disposal took {started.Elapsed}; it must use the short request budget.");
    }

    /// <summary>
    /// 阻塞到测试放行的请求作用域
    /// </summary>
    /// <param name="release">放行信号</param>
    private sealed class BlockingScope(ManualResetEventSlim release) : IServiceScope
    {
        /// <inheritdoc />
        public IServiceProvider ServiceProvider { get; } = new ServiceCollection().BuildServiceProvider();

        /// <inheritdoc />
        public void Dispose() => release.Wait(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// 宿主侧作用域服务的空标记类
    /// </summary>
    /// <remarks>
    /// 宿主侧的作用域服务，根激活时不可被插件单例捕获。
    /// </remarks>
    private sealed class HostScopedDependency;

    /// <summary>
    /// 插件作用域服务索取宿主服务的测试接口
    /// </summary>
    private interface IScopedConsumer;

    /// <summary>
    /// 构造时注入宿主作用域日志工厂的插件服务
    /// </summary>
    /// <param name="loggerFactory">宿主侧的作用域日志工厂</param>
    private sealed class ScopedConsumer(ILoggerFactory loggerFactory) : IScopedConsumer
    {
        /// <summary>
        /// 宿主作用域依赖
        /// </summary>
        public ILoggerFactory LoggerFactory { get; } = loggerFactory;
    }

    /// <summary>
    /// 可释放探针，记录是否被释放
    /// </summary>
    private sealed class DisposableProbe : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool IsDisposed { get; private set; }

        /// <inheritdoc />
        public void Dispose() => IsDisposed = true;
    }

    /// <summary>
    /// 插件单例索取宿主服务的测试接口
    /// </summary>
    private interface ISingletonConsumer;

    /// <summary>
    /// 构造时要求注入宿主作用域服务的插件单例
    /// </summary>
    /// <remarks>
    /// 单例生命周期长于作用域，捕获作用域服务会留下过期引用。
    /// </remarks>
    /// <param name="dependency">宿主侧的作用域服务</param>
    private sealed class SingletonConsumer(HostScopedDependency dependency) : ISingletonConsumer
    {
        /// <summary>
        /// 宿主作用域依赖
        /// </summary>
        public HostScopedDependency Dependency { get; } = dependency;
    }

    /// <summary>
    /// 验证实现类型按原生 DI 规则选择构造器
    /// </summary>
    /// <remarks>
    /// 原生容器忽略 <c>ActivatorUtilitiesConstructor</c>，选择参数最多的可解析构造器。
    /// </remarks>
    [Test]
    public async Task NativeConstructorSelection_MatchesServiceProvider()
    {
        var hostServices = new ServiceCollection().AddSingleton<ConstructorDependency>();
        var root = hostServices.BuildServiceProvider();
        var native = hostServices.AddSingleton<IAttributeConstructorProbe, AttributeConstructorProbe>().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("demo", ServiceDescriptor.Singleton<IAttributeConstructorProbe, AttributeConstructorProbe>());

        var fromNative = native.GetRequiredService<IAttributeConstructorProbe>();
        var fromPlugin = registry.GetPluginProvider("demo").GetRequiredService<IAttributeConstructorProbe>();

        await Assert.That(fromPlugin.Selected).IsEqualTo(fromNative.Selected)
            .Because("plugin implementation types must use the same constructor selection as the native service provider.");
        await Assert.That(fromPlugin.Selected).IsEqualTo("longest");
    }

    /// <summary>
    /// 验证开放泛型与闭合泛型受同一宿主作用域限制
    /// </summary>
    [Test]
    public async Task OpenGenericService_IsGuardedLikeClosedService()
    {
        var hostServices = new ServiceCollection().AddScoped<HostScopedProbe>();
        var root = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("demo", ServiceDescriptor.Singleton<IClosedProbe, ClosedProbe>());
        registry.Register("demo", ServiceDescriptor.Singleton(typeof(IGenericProbe<>), typeof(GenericProbe<>)));

        var closedException = (await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<IClosedProbe>())
            .ThrowsExactly<FurionPluginOperationException>())!;
        var openException = (await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<IGenericProbe<int>>())
            .ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(openException.Code).IsEqualTo(closedException.Code)
            .Because("open generic registrations must be restricted by the same host-scoped fallback rules as closed registrations.");
        await Assert.That(openException.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
    }

    /// <summary>
    /// 验证开放泛型工厂注册不会被静默丢弃
    /// </summary>
    [Test]
    public async Task GetPluginProvider_OpenGenericFactory_ThrowsNativeError()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("demo", ServiceDescriptor.Singleton(typeof(IGenericProbe<>), static _ => new object()));

        var exception = (await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<IGenericProbe<int>>())
            .ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.Message).Contains("open generic implementation type");
    }

    /// <summary>
    /// 验证注册按归属隔离且宿主桥接面照常解析
    /// </summary>
    /// <remarks>
    /// 插件侧只看自有注册，其他插件的注册不可见。
    /// 宿主桥接面仍按全局容器解析。
    /// </remarks>
    [Test]
    public async Task Register_IsIsolatedPerPlugin()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var first = NewView("first", registry);
        var second = NewView("second", registry);

        first.AddSingleton<IReadOnlyList<string>, List<string>>();

        await Assert.That(registry.GetPluginService("first", typeof(IReadOnlyList<string>))).IsTypeOf<List<string>>();
        await Assert.That(registry.GetPluginService("second", typeof(IReadOnlyList<string>))).IsNull();
        await Assert.That(registry.GetService(typeof(IReadOnlyList<string>))).IsTypeOf<List<string>>();
        await Assert.That(registry.GetPluginService("first", typeof(IReadOnlyDictionary<string, string>))).IsNull();
    }

    /// <summary>
    /// 验证同一业务契约被多个插件登记时解析明确失败
    /// </summary>
    [Test]
    public async Task GetService_MultipleOwners_ThrowsInsteadOfLastWins()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var first = NewView("first", registry);
        var second = NewView("second", registry);
        first.AddSingleton<IDynamicProbe, DynamicProbe>();
        second.AddSingleton<IDynamicProbe, DynamicProbe>();

        var exception = (await Assert.That(() => registry.GetService(typeof(IDynamicProbe))).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginCrossPluginAmbiguousCode);
        await Assert.That(exception.Message).Contains("first");
        await Assert.That(exception.Message).Contains("second");
    }

    /// <summary>
    /// 业务契约探针
    /// </summary>
    private interface IDynamicProbe;

    /// <summary>
    /// 业务契约探针实现
    /// </summary>
    private sealed class DynamicProbe : IDynamicProbe;

    /// <summary>
    /// 验证未命中时回退宿主根容器
    /// </summary>
    [Test]
    public async Task GetService_FallsBackToHostRoot()
    {
        var marker = new List<int> { 42 };
        var root = new ServiceCollection().AddSingleton<IReadOnlyList<int>>(marker).BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);

        await Assert.That(registry.GetService(typeof(IReadOnlyList<int>))).IsSameReferenceAs(marker);
        await Assert.That(registry.GetService(typeof(IServiceProvider))).IsSameReferenceAs(registry);
    }

    /// <summary>
    /// 验证插件构造器视图收窄平台控制面并透传宿主框架服务
    /// </summary>
    /// <remarks>
    /// 宿主控制面接口不经授权在插件视图解析为空。
    /// 框架与第三方生态服务照常回退宿主解析。
    /// </remarks>
    [Test]
    public async Task Register_ViewClosesControlSurfaceAndPassesFrameworkSurface()
    {
        var hostService = new List<int> { 7 };
        var root = new ServiceCollection()
            .AddSingleton<IReadOnlyList<int>>(hostService)
            .AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry())
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        var view = NewView("demo", registry);
        view.AddSingleton<BridgedService>();

        var bridged = registry.GetPluginService("demo", typeof(BridgedService)) as BridgedService;

        await Assert.That(bridged).IsNotNull();
        await Assert.That(bridged!.Control).IsNull();
        await Assert.That(bridged.Host).IsSameReferenceAs(hostService);
    }

    /// <summary>
    /// 验证插件卸载成组移除注册
    /// </summary>
    [Test]
    public async Task RemovePlugin_RemovesOwnedRegistrations()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("first", registry).AddSingleton<IReadOnlyList<string>, List<string>>();
        NewView("second", registry).AddSingleton<ISet<string>, HashSet<string>>();

        await Assert.That(registry.RemovePlugin("ghost")).IsFalse();
        await Assert.That(registry.RemovePlugin("first")).IsTrue();

        await Assert.That(registry.GetService(typeof(IReadOnlyList<string>))).IsNull();
        await Assert.That(registry.GetService(typeof(ISet<string>))).IsNotNull();
    }

    /// <summary>
    /// 验证卸载一个插件不重建其他存活插件的容器与单例
    /// </summary>
    /// <remarks>
    /// 只摘除本插件的容器与桥接条目，存活插件的单例不变。
    /// </remarks>
    [Test]
    public async Task RemovePlugin_DoesNotRebuildSurvivingPluginSingletons()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("first", registry).AddSingleton<IReadOnlyList<string>, List<string>>();
        var second = NewView("second", registry);
        second.AddSingleton<ISet<string>, HashSet<string>>();

        var survivingBefore = registry.GetPluginService("second", typeof(ISet<string>));
        await Assert.That(survivingBefore).IsNotNull();

        await Assert.That(registry.RemovePlugin("first")).IsTrue();

        await Assert.That(registry.GetPluginService("second", typeof(ISet<string>))).IsSameReferenceAs(survivingBefore);
        await Assert.That(registry.GetService(typeof(IReadOnlyList<string>))).IsNull();
        await Assert.That(registry.GetService(typeof(ISet<string>))).IsNotNull();
    }

    /// <summary>
    /// 验证桥接重建不释放存活插件单例
    /// </summary>
    [Test]
    public async Task GlobalBridge_Rebuild_DoesNotDisposeSurvivingPluginSingleton()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("first", registry).AddSingleton<DisposableMarker>();

        var viaBridge = (await Assert.That(registry.GetDynamicService(typeof(DisposableMarker))).IsTypeOf<DisposableMarker>())!;

        NewView("second", registry).AddSingleton<ISet<string>, HashSet<string>>();
        _ = registry.GetDynamicService(typeof(ISet<string>));

        await Assert.That(viaBridge.Disposed).IsFalse();
        var again = (await Assert.That(registry.GetDynamicService(typeof(DisposableMarker))).IsTypeOf<DisposableMarker>())!;
        await Assert.That(again).IsSameReferenceAs(viaBridge);
        await Assert.That(again.Disposed).IsFalse();
    }

    /// <summary>
    /// 验证桥接重复解析单例返回同一实例
    /// </summary>
    [Test]
    public async Task GlobalBridge_TransientForward_ResolvesSameOwnerSingleton()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddSingleton<DisposableMarker>();

        var first = registry.GetDynamicService(typeof(DisposableMarker));
        var second = registry.GetDynamicService(typeof(DisposableMarker));

        await Assert.That(second).IsSameReferenceAs(first);
    }

    /// <summary>
    /// 验证并发重建桥接不释放存活单例且解析稳定
    /// </summary>
    /// <remarks>
    /// 重建不得释放仍存活插件的单例。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GlobalBridge_ConcurrentRebuild_DoesNotDisposeSurvivingSingletons(CancellationToken cancellationToken)
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("owner", registry).AddSingleton<DisposableMarker>();
        var singleton = (await Assert.That(registry.GetDynamicService(typeof(DisposableMarker))).IsTypeOf<DisposableMarker>())!;

        var writers = Enumerable.Range(0, 8).Select(index => Task.Run(() =>
        {
            NewView("peer-" + index, registry).AddSingleton<ISet<string>>(_ => new HashSet<string>(StringComparer.Ordinal) { "peer-" + index });
            _ = registry.GetDynamicServices(typeof(ISet<string>)).Count();
        }, cancellationToken));
        var readers = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            for (var index = 0; index < 500; index++)
            {
                await Assert.That(registry.GetDynamicService(typeof(DisposableMarker))).IsSameReferenceAs(singleton);
            }
        }, cancellationToken));

        await Task.WhenAll(writers.Concat(readers)).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await Assert.That(singleton.Disposed).IsFalse();
        await Assert.That(registry.GetDynamicService(typeof(DisposableMarker))).IsSameReferenceAs(singleton);
    }

    /// <summary>
    /// 验证按消费方隔离的服务每个消费方一份并随提供方释放
    /// </summary>
    [Test]
    public async Task PerConsumer_ReturnsCachedInstancePerConsumer_AndDisposesOnOwnerRemoval()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var created = new List<string>();
        registry.Register("owner", new FurionPerConsumerRegistration(typeof(DisposableMarker), context =>
        {
            lock (created)
            {
                created.Add(context.ConsumerPluginId);
            }

            return new DisposableMarker();
        }));

        var resolver = new FurionCrossPluginResolver(registry);

        var firstForA = (await Assert.That(resolver.Resolve(typeof(DisposableMarker), "consumer-a")!.Instance).IsTypeOf<DisposableMarker>())!;
        var secondForA = (await Assert.That(resolver.Resolve(typeof(DisposableMarker), "consumer-a")!.Instance).IsTypeOf<DisposableMarker>())!;
        var firstForB = (await Assert.That(resolver.Resolve(typeof(DisposableMarker), "consumer-b")!.Instance).IsTypeOf<DisposableMarker>())!;

        await Assert.That(secondForA).IsSameReferenceAs(firstForA);
        await Assert.That(firstForB).IsNotSameReferenceAs(firstForA);
        await Assert.That(created).Count().IsEqualTo(2);

        await Assert.That(registry.RemovePlugin("owner")).IsTrue();

        await Assert.That(firstForA.Disposed).IsTrue();
        await Assert.That(firstForB.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证隔离提供方时按消费方缓存的实例只释放一次
    /// </summary>
    /// <remarks>
    /// 隔离时按消费方缓存的单例必须当场释放，否则永久泄漏。
    /// 后续卸载不得重复释放。
    /// </remarks>
    [Test]
    public async Task Quarantine_DisposesPerConsumerSingletonsOnce()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", new FurionPerConsumerRegistration(typeof(CountingDisposable), _ => new CountingDisposable()));
        var resolver = new FurionCrossPluginResolver(registry);

        var firstForA = (await Assert.That(resolver.Resolve(typeof(CountingDisposable), "consumer-a")!.Instance).IsTypeOf<CountingDisposable>())!;
        var firstForB = (await Assert.That(resolver.Resolve(typeof(CountingDisposable), "consumer-b")!.Instance).IsTypeOf<CountingDisposable>())!;

        await Assert.That(registry.Quarantine("owner")).IsTrue();

        await Assert.That(firstForA.DisposeCount).IsEqualTo(1);
        await Assert.That(firstForB.DisposeCount).IsEqualTo(1);
        await Assert.That(registry.ResolveForConsumer(typeof(CountingDisposable), "consumer-a")).IsNull();

        _ = registry.RemovePlugin("owner");
        await Assert.That(firstForA.DisposeCount).IsEqualTo(1);
        await Assert.That(firstForB.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证提供方移除后按消费方解析返回空且不会重建缓存
    /// </summary>
    [Test]
    public async Task ResolveForConsumer_AfterOwnerRemoved_ReturnsNullWithoutRecreating()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var created = 0;
        registry.Register("owner", new FurionPerConsumerRegistration(typeof(DisposableMarker), _ =>
        {
            Interlocked.Increment(ref created);
            return new DisposableMarker();
        }));

        var first = (await Assert.That(registry.ResolveForConsumer(typeof(DisposableMarker), "consumer-a")).IsTypeOf<DisposableMarker>())!;
        await Assert.That(registry.RemovePlugin("owner")).IsTrue();

        await Assert.That(registry.ResolveForConsumer(typeof(DisposableMarker), "consumer-a")).IsNull();
        await Assert.That(first.Disposed).IsTrue();
        await Assert.That(Volatile.Read(ref created)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证撤销按消费方注册时释放已缓存实例并停止解析
    /// </summary>
    [Test]
    public async Task PerConsumer_Unregister_DisposesCachedInstances()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var registration = new FurionPerConsumerRegistration(typeof(DisposableMarker), _ => new DisposableMarker());
        registry.Register("owner", registration);
        var first = (await Assert.That(registry.ResolveForConsumer(typeof(DisposableMarker), "consumer-a")).IsTypeOf<DisposableMarker>())!;

        registry.Unregister("owner", registration);

        await Assert.That(first.Disposed).IsTrue();
        await Assert.That(registry.ResolveForConsumer(typeof(DisposableMarker), "consumer-a")).IsNull();
    }

    /// <summary>
    /// 验证按描述符注销只移除对应生存期的归属登记
    /// </summary>
    [Test]
    public async Task Unregister_RemovesMatchingLifetimeOnly()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var scoped = ServiceDescriptor.Scoped<DisposableMarker, DisposableMarker>();
        var singleton = ServiceDescriptor.Singleton<DisposableMarker, DisposableMarker>();
        registry.Register("owner", scoped);
        registry.Register("owner", singleton);

        registry.Unregister("owner", scoped);

        await Assert.That(registry.GetDynamicLifetime(typeof(DisposableMarker))).IsEqualTo(ServiceLifetime.Singleton);
        var resolved = new FurionCrossPluginResolver(registry).Resolve(typeof(DisposableMarker), "consumer");
        await Assert.That(resolved?.Instance).IsTypeOf<DisposableMarker>();
    }

    /// <summary>
    /// 验证带键实现类型构造时拿到受限视图
    /// </summary>
    [Test]
    public async Task Register_KeyedImplementationType_BridgesRestrictedScope()
    {
        var hostList = new List<int> { 9 };
        var root = new ServiceCollection()
            .AddSingleton<IReadOnlyList<int>>(hostList)
            .AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry())
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        var view = NewView("demo", registry);
        view.AddKeyedSingleton<BridgedService, BridgedService>("k");

        var keyed = (IKeyedServiceProvider)registry.GetPluginProvider("demo");
        var resolved = (await Assert.That(keyed.GetRequiredKeyedService(typeof(BridgedService), "k")).IsTypeOf<BridgedService>())!;

        await Assert.That(resolved.Control).IsNull();
        await Assert.That(resolved.Host).IsSameReferenceAs(hostList);
    }

    /// <summary>
    /// 验证实例描述符按注册实例原样解析
    /// </summary>
    [Test]
    public async Task Register_InstanceDescriptor_ResolvesRegisteredInstance()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        var instance = new List<int> { 42 };
        view.AddSingleton(instance);

        await Assert.That(registry.GetPluginService("demo", typeof(List<int>))).IsSameReferenceAs(instance);
        await Assert.That(registry.GetPluginService("demo", typeof(Dictionary<string, string>))).IsNull();
        var exception = (await Assert.That(() => registry.GetPluginService("demo", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("serviceType");
    }

    /// <summary>
    /// 验证工厂描述符拿到的是本插件的受限视图
    /// </summary>
    [Test]
    public async Task Register_FactoryDescriptor_BridgesRestrictedScope()
    {
        var hostList = new List<int> { 9 };
        var root = new ServiceCollection()
            .AddSingleton<IReadOnlyList<int>>(hostList)
            .AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry())
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        var view = NewView("demo", registry);
        IServiceProvider? factoryProvider = null;
        view.AddSingleton<ISet<string>>(serviceProvider =>
        {
            factoryProvider = serviceProvider;
            return new HashSet<string>(["factory"]);
        });

        var resolved = registry.GetPluginService("demo", typeof(ISet<string>));

        await Assert.That(resolved).IsNotNull();
        await Assert.That((ISet<string>)resolved!).IsEquivalentTo(new[] { "factory" }, CollectionOrdering.Matching);
        await Assert.That(factoryProvider).IsTypeOf<FurionPluginServiceScope>();
        await Assert.That(factoryProvider!.GetService(typeof(IServiceProvider))).IsSameReferenceAs(factoryProvider);
        await Assert.That(factoryProvider.GetService(typeof(IReadOnlyList<int>))).IsSameReferenceAs(hostList);
        await Assert.That(factoryProvider.GetService(typeof(IFurionPluginRegistry))).IsNull();
    }

    /// <summary>
    /// 验证瞬态注册每次解析均产生新实例
    /// </summary>
    [Test]
    public async Task Register_Transient_ProducesDistinctInstances()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddTransient<List<string>, List<string>>();

        await Assert.That(registry.GetPluginService("demo", typeof(List<string>))).IsNotSameReferenceAs(registry.GetPluginService("demo", typeof(List<string>)));
    }

    /// <summary>
    /// 验证封存后注册按冻结错误码快速失败
    /// </summary>
    [Test]
    public async Task Register_AfterSeal_ThrowsFrozenCode()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddSingleton<IReadOnlyList<string>, List<string>>();
        registry.Seal("demo");

        var exception = (await Assert.That(() => view.AddSingleton<ISet<string>, HashSet<string>>()).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.runtime_registration_closed");
        await Assert.That(registry.GetPluginService("demo", typeof(IReadOnlyList<string>))).IsNotNull();
    }

    /// <summary>
    /// 验证卸载解封后可重新注册
    /// </summary>
    [Test]
    public async Task Register_AfterRemovePlugin_SealIsLifted()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddSingleton<IReadOnlyList<string>, List<string>>();
        registry.Seal("demo");
        registry.RemovePlugin("demo");

        view.AddSingleton<ISet<string>, HashSet<string>>();
        await Assert.That(registry.GetPluginService("demo", typeof(ISet<string>))).IsNotNull();
    }

    /// <summary>
    /// 验证实现类型构造抛错按激活失败归因到插件并保留原始异常
    /// </summary>
    [Test]
    public async Task Resolve_ThrowingConstructor_IsAttributedAsActivationFailure()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddSingleton<IThrowingService, ThrowingImplementation>();

        var exception = (await Assert.That(() => registry.GetPluginService("demo", typeof(IThrowingService))).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.activation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>
    /// 验证激活工厂抛错按激活失败归因到插件并保留原始异常
    /// </summary>
    [Test]
    public async Task Resolve_ThrowingFactory_IsAttributedAsActivationFailure()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddSingleton<IThrowingService>(static _ => throw new InvalidOperationException("factory boom"));

        var exception = (await Assert.That(() => registry.GetPluginService("demo", typeof(IThrowingService))).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.activation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>
    /// 验证激活成功路径不引入包装、返回插件实例
    /// </summary>
    [Test]
    public async Task Resolve_HealthyFactory_ReturnsInstanceWithoutWrapping()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        var instance = new HealthyImplementation();
        view.AddSingleton<IThrowingService>(_ => instance);

        await Assert.That(registry.GetPluginService("demo", typeof(IThrowingService))).IsSameReferenceAs(instance);
    }

    /// <summary>
    /// 验证单例释放挂死时卸载按限时返回且注册表可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RemovePlugin_HangingSingletonDispose_IsBoundedAndKeepsRegistryUsable(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                ShutdownTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider(), options: options);
        var plugin = NewView("hang", registry);
        plugin.AddSingleton<HangingDisposable>();
        var hanging = (HangingDisposable?)registry.GetPluginService("hang", typeof(HangingDisposable));

        try
        {
            var removed = await Task.Run(() => registry.RemovePlugin("hang"))
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            await Assert.That(removed).IsTrue();

            var survivor = NewView("other", registry);
            survivor.AddSingleton<IReadOnlyList<string>, List<string>>();
            await Assert.That(registry.GetPluginService("other", typeof(IReadOnlyList<string>))).IsNotNull();
        }
        finally
        {
            hanging!.Release();
        }
    }

    /// <summary>
    /// 验证桥接作用域内服务释放挂死时按限时返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateScope_HangingScopedDispose_IsBounded(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                ShutdownTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider(), options: options);
        NewView("hang", registry).AddScoped<HangingDisposable, HangingDisposable>();

        var bridge = registry.CreateScope();
        var hanging = bridge.ServiceProvider.GetService<HangingDisposable>();
        await Assert.That(hanging).IsNotNull();

        try
        {
            await ((IAsyncDisposable)bridge).DisposeAsync().AsTask()
                .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        finally
        {
            hanging!.Release();
        }
    }

    /// <summary>
    /// 验证一个插件作用域释放抛错不阻断其余插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CreateScope_OnePluginScopedDisposeThrows_OtherPluginStillReleased(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                ShutdownTimeout = TimeSpan.FromMilliseconds(120)
            }
        };
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider(), options: options);
        NewView("bad", registry).AddScoped<ThrowingDisposeMarker, ThrowingDisposeMarker>();
        NewView("good", registry).AddScoped<DisposableMarker, DisposableMarker>();

        var bridge = registry.CreateScope();
        var throwing = bridge.ServiceProvider.GetService<ThrowingDisposeMarker>();
        var healthy = bridge.ServiceProvider.GetService<DisposableMarker>();
        await Assert.That(throwing).IsNotNull();
        await Assert.That(healthy).IsNotNull();

        await ((IAsyncDisposable)bridge).DisposeAsync().AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(((DisposableMarker)healthy!).Disposed).IsTrue();
    }

    /// <summary>
    /// 验证桥接请求作用域释放不误放插件单例
    /// </summary>
    /// <remarks>
    /// 插件单例随插件卸载释放，不随请求结束释放。
    /// </remarks>
    [Test]
    public async Task CreateScope_DisposeDoesNotReleasePluginSingleton()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddSingleton<DisposableMarker>();
        var singleton = registry.GetPluginService("demo", typeof(DisposableMarker)) as DisposableMarker;
        await Assert.That(singleton).IsNotNull();

        using (var bridgeScope = registry.CreateScope())
        {
            await Assert.That(bridgeScope.ServiceProvider.GetService<DisposableMarker>()).IsSameReferenceAs(singleton);
        }

        await Assert.That(singleton!.Disposed).IsFalse();

        await Assert.That(registry.RemovePlugin("demo")).IsTrue();
        await Assert.That(singleton.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证桥接作用域异步释放且不误放插件单例
    /// </summary>
    [Test]
    public async Task CreateScope_AsyncDisposeDoesNotReleasePluginSingleton()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddSingleton<DisposableMarker>();
        var singleton = registry.GetPluginService("demo", typeof(DisposableMarker)) as DisposableMarker;
        await Assert.That(singleton).IsNotNull();

        var bridgeScope = registry.CreateScope();
        await Assert.That(bridgeScope).IsAssignableTo<IAsyncDisposable>();
        await Assert.That(bridgeScope.ServiceProvider.GetService<DisposableMarker>()).IsSameReferenceAs(singleton);
        await ((IAsyncDisposable)bridgeScope).DisposeAsync();

        await Assert.That(singleton!.Disposed).IsFalse();
    }

    /// <summary>
    /// 验证插件作用域异步释放只实现异步释放的服务
    /// </summary>
    [Test]
    public async Task PluginScope_AsyncDispose_ReleasesAsyncOnlyScopedService()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddScoped<AsyncOnlyMarker, AsyncOnlyMarker>();
        var factory = (IServiceScopeFactory?)registry.GetPluginProvider("demo").GetService(typeof(IServiceScopeFactory));
        await Assert.That(factory).IsNotNull();

        var scope = factory!.CreateScope();
        await Assert.That(scope).IsAssignableTo<IAsyncDisposable>();
        var service = scope.ServiceProvider.GetService(typeof(AsyncOnlyMarker)) as AsyncOnlyMarker;
        await Assert.That(service).IsNotNull();
        await ((IAsyncDisposable)scope).DisposeAsync();

        await Assert.That(service!.AsyncDisposed).IsTrue();
    }

    /// <summary>
    /// 验证卸载时异步释放只实现异步释放的单例
    /// </summary>
    [Test]
    public async Task RemovePlugin_AsyncOnlySingleton_IsReleasedAsync()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry).AddSingleton<AsyncOnlyMarker>();
        var singleton = registry.GetPluginService("demo", typeof(AsyncOnlyMarker)) as AsyncOnlyMarker;
        await Assert.That(singleton).IsNotNull();

        await Assert.That(registry.RemovePlugin("demo")).IsTrue();

        await Assert.That(singleton!.AsyncDisposed).IsTrue();
    }

    /// <summary>
    /// 验证请求作用域内 scoped 构造依赖每请求独立
    /// </summary>
    [Test]
    public async Task CreateScope_ScopedConstructorDependency_IsPerRequestAndReleasedWithRequest()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddScoped<ScopedDependencyMarker, ScopedDependencyMarker>();
        view.AddScoped<ScopedConsumerMarker, ScopedConsumerMarker>();

        ScopedDependencyMarker firstDependency;
        ScopedDependencyMarker secondDependency;
        using (var firstScope = registry.CreateScope())
        {
            var firstConsumer = (ScopedConsumerMarker)firstScope.ServiceProvider.GetRequiredService<ScopedConsumerMarker>();
            firstDependency = firstConsumer.Dependency;

            using (var secondScope = registry.CreateScope())
            {
                var secondConsumer = (ScopedConsumerMarker)secondScope.ServiceProvider.GetRequiredService<ScopedConsumerMarker>();
                secondDependency = secondConsumer.Dependency;

                await Assert.That(secondConsumer).IsNotSameReferenceAs(firstConsumer);
                await Assert.That(secondDependency).IsNotSameReferenceAs(firstDependency);
            }

            await Assert.That(secondDependency.Disposed).IsTrue();
            await Assert.That(firstDependency.Disposed).IsFalse();
        }

        await Assert.That(firstDependency.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证插件作用域内 scoped 构造依赖每请求独立
    /// </summary>
    [Test]
    public async Task PluginScope_ScopedConstructorDependency_IsPerRequestAndDisposedWithScope()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddScoped<ScopedDependencyMarker, ScopedDependencyMarker>();
        view.AddScoped<ScopedConsumerMarker, ScopedConsumerMarker>();

        var firstScope = registry.CreatePluginScope("demo");
        var firstConsumer = (ScopedConsumerMarker)firstScope.ServiceProvider.GetRequiredService<ScopedConsumerMarker>();

        var secondScope = registry.CreatePluginScope("demo");
        var secondConsumer = (ScopedConsumerMarker)secondScope.ServiceProvider.GetRequiredService<ScopedConsumerMarker>();

        await Assert.That(secondConsumer).IsNotSameReferenceAs(firstConsumer);
        await Assert.That(secondConsumer.Dependency).IsNotSameReferenceAs(firstConsumer.Dependency);

        secondScope.Dispose();
        await Assert.That(secondConsumer.Dependency.Disposed).IsTrue();
        await Assert.That(firstConsumer.Dependency.Disposed).IsFalse();

        firstScope.Dispose();
        await Assert.That(firstConsumer.Dependency.Disposed).IsTrue();
    }

    /// <summary>
    /// 验证一万个插件各注册同名接口实现时解析互不串
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandPlugins_BridgeResolutionAndRemovalStayCorrect(CancellationToken cancellationToken)
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        const int pluginCount = 10_000;

        for (var index = 0; index < pluginCount; index++)
        {
            var pluginId = "p" + index.ToString(CultureInfo.InvariantCulture);
            NewView(pluginId, registry).AddSingleton<ISet<string>>(_ => new HashSet<string>(StringComparer.Ordinal) { pluginId });
        }

        var all = registry.GetDynamicServices(typeof(ISet<string>)).Cast<ISet<string>>().ToList();

        await Assert.That(all).Count().IsEqualTo(pluginCount);
        await Assert.That(all.Select(static set => set.First()).Distinct(StringComparer.Ordinal)).Count().IsEqualTo(pluginCount);

        await Assert.That(registry.RemovePlugin("p0")).IsTrue();
        var afterRemoval = registry.GetDynamicServices(typeof(ISet<string>)).Cast<ISet<string>>().ToList();
        await Assert.That(afterRemoval).Count().IsEqualTo(pluginCount - 1);

        var first = registry.GetPluginService("p1", typeof(ISet<string>));
        var again = registry.GetPluginService("p1", typeof(ISet<string>));
        await Assert.That(again).IsSameReferenceAs(first);
        await Assert.That((ISet<string>)first!).Contains("p1");
    }

    /// <summary>
    /// 验证带键注册按键解析，缺失时返回空或抛出
    /// </summary>
    [Test]
    public async Task Register_KeyedServices_ResolveByKey()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddKeyedSingleton<IMultiInstance, FirstInstance>("a");
        view.AddKeyedSingleton<IMultiInstance, SecondInstance>("b");

        var keyed = (IKeyedServiceProvider)registry.GetPluginProvider("demo");
        await Assert.That(keyed.GetRequiredKeyedService(typeof(IMultiInstance), "a")).IsTypeOf<FirstInstance>();
        await Assert.That(keyed.GetRequiredKeyedService(typeof(IMultiInstance), "b")).IsTypeOf<SecondInstance>();
        await Assert.That(keyed.GetKeyedService(typeof(IMultiInstance), "missing")).IsNull();
        await Assert.That(() => keyed.GetRequiredKeyedService(typeof(IMultiInstance), "missing")).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证同一契约多个实现解析为集合
    /// </summary>
    [Test]
    public async Task Register_MultipleImplementations_ResolvesCollection()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry)
            .AddSingleton<IMultiInstance, FirstInstance>()
            .AddSingleton<IMultiInstance, SecondInstance>()
            .AddSingleton<IMultiInstance, ThirdInstance>();

        var all = registry.GetPluginProvider("demo").GetServices<IMultiInstance>().ToList();

        await Assert.That(all).Count().IsEqualTo(3);
        await Assert.That(all[0]).IsTypeOf<FirstInstance>();
        await Assert.That(all[1]).IsTypeOf<SecondInstance>();
        await Assert.That(all[2]).IsTypeOf<ThirdInstance>();
    }

    /// <summary>
    /// 验证必填服务缺失直接抛出
    /// </summary>
    [Test]
    public async Task GetRequiredService_Missing_Throws()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        NewView("demo", registry);

        await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<IMultiInstance>()).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService(typeof(IMultiInstance))).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证原生 <c>TryAdd</c> 与 <c>Replace</c> 经受控集合生效
    /// </summary>
    [Test]
    public async Task NativeExtensions_TryAddAndReplace_ApplyThroughControlledCollection()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.TryAddSingleton<IMultiInstance, FirstInstance>();
        view.TryAddSingleton<IMultiInstance, SecondInstance>();

        await Assert.That(registry.GetPluginProvider("demo").GetRequiredService<IMultiInstance>()).IsTypeOf<FirstInstance>();

        view.Replace(ServiceDescriptor.Singleton<IMultiInstance, ThirdInstance>());

        await Assert.That(registry.GetPluginProvider("demo").GetRequiredService<IMultiInstance>()).IsTypeOf<ThirdInstance>();
        await Assert.That(registry.GetPluginProvider("demo").GetServices<IMultiInstance>()).HasSingleItem();
    }

    /// <summary>
    /// 验证第三方扩展 <c>AddHttpClient</c> 原样可用
    /// </summary>
    [Test]
    public async Task ThirdPartyExtensions_AddHttpClient_RegistersThroughControlledCollection()
    {
        var root = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        NewView("demo", registry).AddHttpClient();

        await Assert.That(registry.GetPluginService("demo", typeof(IHttpClientFactory))).IsNotNull();
    }

    /// <summary>
    /// 验证宿主已有 HTTP 客户端工厂时插件复用宿主实例
    /// </summary>
    [Test]
    public async Task ThirdPartyExtensions_AddHttpClient_UsesHostFactoryWhenHostProvidesIt()
    {
        var hostServices = new ServiceCollection().AddLogging().AddHttpClient();
        using var hostRoot = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        NewView("demo", registry).AddHttpClient();

        await Assert.That(registry.GetPluginService("demo", typeof(IHttpClientFactory)))
            .IsSameReferenceAs(hostRoot.GetRequiredService<IHttpClientFactory>());
    }

    /// <summary>
    /// 验证插件自有 HTTP 客户端工厂实现优先于宿主回退
    /// </summary>
    [Test]
    public async Task ThirdPartyExtensions_AddHttpClient_PluginOwnedFactoryWins()
    {
        var hostServices = new ServiceCollection().AddLogging().AddHttpClient();
        using var hostRoot = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        NewView("demo", registry).AddSingleton<IHttpClientFactory, PluginHttpClientFactory>();

        await Assert.That(registry.GetPluginService("demo", typeof(IHttpClientFactory))).IsTypeOf<PluginHttpClientFactory>();
    }

    /// <summary>
    /// 验证封存后移除与清空抛出插件操作异常
    /// </summary>
    [Test]
    public async Task Remove_AfterSeal_ThrowsFrozenCode()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddSingleton<IMultiInstance, FirstInstance>();
        var descriptor = view.Single(static entry => entry.ServiceType == typeof(IMultiInstance));
        registry.Seal("demo");

        await Assert.That(() => view.Remove(descriptor)).ThrowsExactly<FurionPluginOperationException>();
        await Assert.That(view.Clear).ThrowsExactly<FurionPluginOperationException>();
        await Assert.That(registry.GetPluginService("demo", typeof(IMultiInstance))).IsNotNull();
    }

    /// <summary>
    /// 验证卸载成组移除带键与多实现注册
    /// </summary>
    [Test]
    public async Task RemovePlugin_RemovesKeyedAndCollectionRegistrations()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        var view = NewView("demo", registry);
        view.AddKeyedSingleton<IMultiInstance, FirstInstance>("a");
        view.AddSingleton<IMultiInstance, SecondInstance>();
        view.AddSingleton<IMultiInstance, ThirdInstance>();

        await Assert.That(registry.RemovePlugin("demo")).IsTrue();

        await Assert.That(registry.GetDynamicServices(typeof(IMultiInstance))).IsEmpty();
        await Assert.That(registry.GetPluginService("demo", typeof(IMultiInstance))).IsNull();
    }

    /// <summary>
    /// 验证单例构造失败按插件归因且不替换容器
    /// </summary>
    [Test]
    public async Task SingletonConstructor_Throws_IsAttributedWithoutContainerReplacement()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("demo", ServiceDescriptor.Singleton<ISlowService>(static _ => throw new InvalidOperationException("boom")));
        var provider = registry.GetPluginProvider("demo");

        var exception = (await Assert.That(() => provider.GetRequiredService<ISlowService>()).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
        await Assert.That(registry.GetPluginProvider("demo")).IsSameReferenceAs(provider);
    }

    /// <summary>
    /// 验证插件服务的循环依赖被判失败，而不是无限递归
    /// </summary>
    [Test]
    public async Task CircularDependency_ThrowsActivationFailure()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("demo", ServiceDescriptor.Singleton<ICycleAlpha, CycleAlpha>());
        registry.Register("demo", ServiceDescriptor.Singleton<ICycleBeta, CycleBeta>());

        var exception = (await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<ICycleAlpha>()).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).Contains("circular dependency").WithComparison(StringComparison.OrdinalIgnoreCase)
            .Because("constructor cycles are detected by the native DI container after the implementation types keep their native descriptors.");
    }

    /// <summary>
    /// 验证服务工厂解析自身时被判失败，而不是无限递归
    /// </summary>
    [Test]
    public async Task SelfResolvingFactory_ThrowsActivationFailure()
    {
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("demo", ServiceDescriptor.Singleton(services => services.GetRequiredService<ICycleAlpha>()));

        var exception = (await Assert.That(() => registry.GetPluginProvider("demo").GetRequiredService<ICycleAlpha>()).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
        await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>();
    }

    /// <summary>
    /// 创建路由到注册表的测试用服务集合
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="registry">动态服务注册表</param>
    /// <returns>增删改都同步到注册表的服务集合</returns>
    private static PluginView NewView(string pluginId, FurionDynamicServiceRegistry registry) => new(pluginId, registry);

    /// <summary>
    /// 循环依赖的一端
    /// </summary>
    private interface ICycleAlpha;

    /// <summary>
    /// 循环依赖的另一端
    /// </summary>
    private interface ICycleBeta;

    /// <summary>
    /// 挂死构造测试服务
    /// </summary>
    private interface ISlowService;

    /// <summary>
    /// 构造时阻塞超过限时的服务
    /// </summary>
    private sealed class SlowService : ISlowService
    {
        /// <summary>
        /// 初始化慢服务
        /// </summary>
        public SlowService() => _ = new ManualResetEventSlim(false).Wait(TimeSpan.FromMilliseconds(500));
    }

    /// <summary>
    /// 构造时索取另一端的服务
    /// </summary>
    /// <param name="beta">另一端的服务</param>
    private sealed class CycleAlpha(ICycleBeta beta) : ICycleAlpha
    {
        /// <summary>
        /// 另一端的服务实例
        /// </summary>
        public ICycleBeta Beta { get; } = beta;
    }

    /// <summary>
    /// 构造时索取另一端的服务
    /// </summary>
    /// <param name="alpha">另一端的服务</param>
    private sealed class CycleBeta(ICycleAlpha alpha) : ICycleBeta
    {
        /// <summary>
        /// 另一端的服务实例
        /// </summary>
        public ICycleAlpha Alpha { get; } = alpha;
    }

    /// <summary>
    /// 同时索取控制面与框架服务的桥接服务
    /// </summary>
    /// <remarks>
    /// 构造时分别取 <see cref="IFurionPluginRegistry" /> 与宿主的只读整数列表。
    /// </remarks>
    private sealed class BridgedService
    {
        /// <summary>
        /// 初始化桥接服务
        /// </summary>
        /// <param name="services">本插件的受限服务视图</param>
        public BridgedService(IServiceProvider services)
        {
            Control = services.GetService(typeof(IFurionPluginRegistry));
            Host = services.GetService(typeof(IReadOnlyList<int>));
        }

        /// <summary>
        /// 平台控制面解析结果
        /// </summary>
        public object? Control { get; }

        /// <summary>
        /// 宿主框架服务解析结果
        /// </summary>
        public object? Host { get; }
    }

    /// <summary>
    /// 能记录自己是否被释放的假单例
    /// </summary>
    /// <remarks>
    /// 释放时只把已释放标记置为真。
    /// </remarks>
    private sealed class DisposableMarker : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }

    /// <summary>
    /// 记录释放次数的可释放探针
    /// </summary>
    private sealed class CountingDisposable : IDisposable
    {
        /// <summary>
        /// 已释放次数
        /// </summary>
        public int DisposeCount => _disposeCount;

        /// <summary>
        /// 释放次数存储
        /// </summary>
        private int _disposeCount;

        /// <inheritdoc />
        public void Dispose() => Interlocked.Increment(ref _disposeCount);
    }

    /// <summary>
    /// 只实现异步释放的假服务
    /// </summary>
    /// <remarks>
    /// 只实现异步释放，释放时把已异步释放标记置为真。
    /// </remarks>
    private sealed class AsyncOnlyMarker : IAsyncDisposable
    {
        /// <summary>
        /// 是否已异步释放
        /// </summary>
        public bool AsyncDisposed { get; private set; }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            AsyncDisposed = true;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 作用域构造依赖的释放标记假服务
    /// </summary>
    /// <remarks>
    /// 注册为作用域服务，释放时把已释放标记置为真。
    /// </remarks>
    private sealed class ScopedDependencyMarker : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }

    /// <summary>
    /// 构造时注入作用域依赖的消费者服务
    /// </summary>
    /// <remarks>
    /// 注册为作用域服务，构造时注入 <see cref="ScopedDependencyMarker" />。
    /// </remarks>
    private sealed class ScopedConsumerMarker
    {
        /// <summary>
        /// 初始化 scoped 消费者
        /// </summary>
        /// <param name="dependency">scoped 构造依赖</param>
        public ScopedConsumerMarker(ScopedDependencyMarker dependency) => Dependency = dependency;

        /// <summary>
        /// scoped 构造依赖
        /// </summary>
        public ScopedDependencyMarker Dependency { get; }
    }

    /// <summary>
    /// 释放时一直阻塞的假单例
    /// </summary>
    /// <remarks>
    /// 释放时最多等待放行信号 30 秒，超时自行解除。
    /// </remarks>
    private sealed class HangingDisposable : IDisposable
    {
        /// <summary>
        /// 阻塞信号
        /// </summary>
        private readonly ManualResetEventSlim _gate = new();

        /// <summary>
        /// 放行阻塞的释放线程
        /// </summary>
        public void Release()
        {
            _gate.Set();
            _gate.Dispose();
        }

        /// <inheritdoc />
        public void Dispose() => _gate.Wait(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// 释放时直接抛异常的假 scoped 服务
    /// </summary>
    /// <remarks>
    /// 释放时固定抛出 <see cref="InvalidOperationException" />。
    /// </remarks>
    private sealed class ThrowingDisposeMarker : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => throw new InvalidOperationException("dispose boom");
    }

    /// <summary>
    /// 多个实现共用的测试标记接口
    /// </summary>
    private interface IMultiInstance;

    /// <summary>
    /// 多实例契约的第一个空实现
    /// </summary>
    private sealed class FirstInstance : IMultiInstance;

    /// <summary>
    /// 多实例契约的第二个空实现
    /// </summary>
    private sealed class SecondInstance : IMultiInstance;

    /// <summary>
    /// 多实例契约的第三个空实现
    /// </summary>
    private sealed class ThirdInstance : IMultiInstance;

    /// <summary>
    /// 激活失败归因测试用的服务契约
    /// </summary>
    private interface IThrowingService;

    /// <summary>
    /// 构造函数直接抛异常的实现
    /// </summary>
    /// <remarks>
    /// 构造函数固定抛出 <see cref="InvalidOperationException" />。
    /// </remarks>
    private sealed class ThrowingImplementation : IThrowingService
    {
        /// <summary>
        /// 初始化抛错实现
        /// </summary>
        public ThrowingImplementation() => throw new InvalidOperationException("ctor boom");
    }

    /// <summary>
    /// 正常激活的对照实现
    /// </summary>
    private sealed class HealthyImplementation : IThrowingService;

    /// <summary>
    /// 模拟插件注册入口的测试用服务集合
    /// </summary>
    /// <remarks>
    /// 增删改立刻同步到动态服务注册表，并记在本插件名下。
    /// </remarks>
    private sealed class PluginView : IServiceCollection
    {
        /// <summary>
        /// 归属插件标识
        /// </summary>
        private readonly string _pluginId;

        /// <summary>
        /// 动态服务注册表
        /// </summary>
        private readonly FurionDynamicServiceRegistry _registry;

        /// <summary>
        /// 本地登记项
        /// </summary>
        private readonly List<ServiceDescriptor> _items = [];

        /// <summary>
        /// 初始化测试用服务集合
        /// </summary>
        /// <param name="pluginId">归属插件标识</param>
        /// <param name="registry">动态服务注册表</param>
        public PluginView(string pluginId, FurionDynamicServiceRegistry registry)
        {
            _pluginId = pluginId;
            _registry = registry;
        }

        /// <inheritdoc />
        public int Count => _items.Count;

        /// <inheritdoc />
        public bool IsReadOnly => false;

        /// <inheritdoc />
        public ServiceDescriptor this[int index]
        {
            get => _items[index];
            set
            {
                var old = _items[index];
                _registry.Unregister(_pluginId, old);
                _registry.Register(_pluginId, value);
                _items[index] = value;
            }
        }

        /// <inheritdoc />
        public void Add(ServiceDescriptor item)
        {
            _registry.Register(_pluginId, item);
            _items.Add(item);
        }

        /// <inheritdoc />
        public void Insert(int index, ServiceDescriptor item)
        {
            _registry.Register(_pluginId, item);
            _items.Insert(index, item);
        }

        /// <inheritdoc />
        public bool Remove(ServiceDescriptor item)
        {
            _registry.Unregister(_pluginId, item);
            return _items.Remove(item);
        }

        /// <inheritdoc />
        public void RemoveAt(int index)
        {
            var item = _items[index];
            _registry.Unregister(_pluginId, item);
            _items.RemoveAt(index);
        }

        /// <inheritdoc />
        public void Clear()
        {
            foreach (var item in _items)
            {
                _registry.Unregister(_pluginId, item);
            }

            _items.Clear();
        }

        /// <inheritdoc />
        public bool Contains(ServiceDescriptor item) => _items.Contains(item);

        /// <inheritdoc />
        public void CopyTo(ServiceDescriptor[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);

        /// <inheritdoc />
        public int IndexOf(ServiceDescriptor item) => _items.IndexOf(item);

        /// <inheritdoc />
        public IEnumerator<ServiceDescriptor> GetEnumerator() => _items.GetEnumerator();

        /// <inheritdoc />
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// 验证宿主解析面构造挂死时按插件限时失败关闭
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConstructorHangs_HostResolutionIsBounded(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var root = new ServiceCollection().BuildServiceProvider();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromMilliseconds(200) }
        };
        var registry = new FurionDynamicServiceRegistry(root, options: options);
        registry.Register("hang-plugin", ServiceDescriptor.Singleton<HangingService, HangingService>());
        var stopwatch = Stopwatch.StartNew();
        FurionPluginOperationException? failure = null;
        try
        {
            _ = registry.GetService(typeof(HangingService));
        }
        catch (FurionPluginOperationException exception)
        {
            failure = exception;
        }
        finally
        {
            stopwatch.Stop();
            HangingService.Release();
        }

        await Assert.That(failure).IsNotNull()
            .Because("host-face resolution must fail closed when a plugin constructor hangs.");
        await Assert.That(failure!.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// 构造即挂住的测试服务
    /// </summary>
    private sealed class HangingService
    {
        /// <summary>
        /// 放行构造的信号门闩
        /// </summary>
        private static readonly ManualResetEventSlim s_gate = new(false);

        /// <summary>
        /// 构造时挂住等待放行
        /// </summary>
        public HangingService() => _ = s_gate.Wait(TimeSpan.FromSeconds(10));

        /// <summary>
        /// 放行被挂住的构造
        /// </summary>
        public static void Release() => s_gate.Set();
    }

    /// <summary>
    /// 记录构造线程的探针服务
    /// </summary>
    private sealed class ThreadProbe
    {
        /// <summary>
        /// 创建探针并记录当前线程
        /// </summary>
        public ThreadProbe() => CreatedOnThreadId = Environment.CurrentManagedThreadId;

        /// <summary>
        /// 构造发生的托管线程标识
        /// </summary>
        public int CreatedOnThreadId { get; }
    }

    /// <summary>
    /// 供多归属请求解析测试使用的共享契约
    /// </summary>
    private interface ISharedRequestProbe;

    /// <summary>
    /// 共享契约实现
    /// </summary>
    private sealed class SharedRequestProbe : ISharedRequestProbe;

    /// <summary>
    /// 供 null key 回退测试使用的非键控契约
    /// </summary>
    private interface IUnkeyedRequestProbe;

    /// <summary>
    /// 非键控契约实现
    /// </summary>
    private sealed class UnkeyedRequestProbe : IUnkeyedRequestProbe;

    /// <summary>
    /// 构造器依赖
    /// </summary>
    public sealed class ConstructorDependency;

    /// <summary>
    /// 构造器选择探针契约
    /// </summary>
    public interface IAttributeConstructorProbe
    {
        /// <summary>
        /// 实际选中的构造器标记
        /// </summary>
        string Selected { get; }
    }

    /// <summary>
    /// 带构造器标记的探针实现
    /// </summary>
    public sealed class AttributeConstructorProbe : IAttributeConstructorProbe
    {
        /// <summary>
        /// 标记构造器
        /// </summary>
        [ActivatorUtilitiesConstructor]
        public AttributeConstructorProbe() => Selected = "attribute";

        /// <summary>
        /// 参数最多的构造器
        /// </summary>
        /// <param name="dependency">构造器依赖</param>
        public AttributeConstructorProbe(ConstructorDependency dependency) => Selected = "longest";

        /// <inheritdoc />
        public string Selected { get; }
    }

    /// <summary>
    /// 宿主作用域探针
    /// </summary>
    public sealed class HostScopedProbe;

    /// <summary>
    /// 闭合泛型探针契约
    /// </summary>
    public interface IClosedProbe;

    /// <summary>
    /// 闭合泛型探针实现
    /// </summary>
    /// <param name="dependency">宿主作用域依赖</param>
    public sealed class ClosedProbe(HostScopedProbe dependency) : IClosedProbe
    {
        /// <summary>
        /// 宿主作用域依赖
        /// </summary>
        public HostScopedProbe Dependency { get; } = dependency;
    }

    /// <summary>
    /// 插件自有 HTTP 客户端工厂
    /// </summary>
    public sealed class PluginHttpClientFactory : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new();
    }

    /// <summary>
    /// 开放泛型探针契约
    /// </summary>
    /// <typeparam name="T">类型参数</typeparam>
    public interface IGenericProbe<T>;

    /// <summary>
    /// 开放泛型探针实现
    /// </summary>
    /// <typeparam name="T">类型参数</typeparam>
    /// <param name="dependency">宿主作用域依赖</param>
    public sealed class GenericProbe<T>(HostScopedProbe dependency) : IGenericProbe<T>
    {
        /// <summary>
        /// 宿主作用域依赖
        /// </summary>
        public HostScopedProbe Dependency { get; } = dependency;
    }
}
