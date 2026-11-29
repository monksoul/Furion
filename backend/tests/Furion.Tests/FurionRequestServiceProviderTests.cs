// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 请求级回退服务提供器测试
/// </summary>
/// <remarks>
/// 请求级服务提供器先问宿主容器，取不到再问插件动态注册表。
/// 覆盖作用域生命周期、惰性创建与端点处理器注入运行时服务。
/// </remarks>
public sealed class FurionRequestServiceProviderTests
{
    /// <summary>
    /// 验证解析回退链宿主请求作用域优先于动态注册表
    /// </summary>
    [Test]
    public async Task GetService_HostFirstThenRegistry()
    {
        var marker = new List<int> { 1 };
        var root = new ServiceCollection().AddSingleton<IReadOnlyList<int>>(marker).BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("demo", ServiceDescriptor.Singleton<IReadOnlyList<string>, List<string>>());
        using var provider = new FurionRequestServiceProvider(root, registry);

        await Assert.That(provider.GetService(typeof(IReadOnlyList<int>))).IsSameReferenceAs(marker);
        await Assert.That(provider.GetService(typeof(IReadOnlyList<string>))).IsTypeOf<List<string>>();
        await Assert.That(provider.GetService(typeof(IReadOnlyDictionary<string, string>))).IsNull();
    }

    /// <summary>
    /// 验证能力探测接口按原生语义取回并强转成功
    /// </summary>
    /// <remarks>
    /// 调用方按 IServiceProviderIsService 探测服务时不应强转失败。
    /// </remarks>
    [Test]
    public async Task GetService_ServiceProviderIsService_IsCastable()
    {
        var root = new ServiceCollection().AddSingleton<IMarker, PluginMarker>().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        var isService = (await Assert.That(provider.GetService(typeof(IServiceProviderIsService))).IsAssignableTo<IServiceProviderIsService>())!;
        await Assert.That(isService.IsService(typeof(IMarker))).IsTrue();
        await Assert.That(isService.IsService(typeof(IServiceProvider))).IsTrue();
        await Assert.That(isService.IsService(typeof(FurionRequestServiceProviderTests))).IsFalse();
    }

    /// <summary>
    /// 验证键控服务直通宿主容器
    /// </summary>
    [Test]
    public async Task GetKeyedService_ForwardsToHost()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton<IMarker, KeyedA>("a");
        services.AddKeyedSingleton<IMarker, KeyedB>("b");
        var root = services.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        await Assert.That(((IKeyedServiceProvider)provider).GetKeyedService(typeof(IMarker), "a")).IsTypeOf<KeyedA>();
        await Assert.That(((IKeyedServiceProvider)provider).GetKeyedService(typeof(IMarker), "b")).IsTypeOf<KeyedB>();
        var exception = (await Assert.That(() => provider.GetRequiredKeyedService(typeof(IMarker), "missing")).ThrowsExactly<InvalidOperationException>())!;
        await Assert.That(exception.Message).Contains("has been registered");
    }

    /// <summary>
    /// 验证命中键控服务时必取原实例
    /// </summary>
    [Test]
    public async Task GetRequiredKeyedService_Hit_ReturnsInstance()
    {
        var marker = new KeyedA();
        var services = new ServiceCollection();
        services.AddKeyedSingleton<IMarker>("a", marker);
        var root = services.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        await Assert.That(provider.GetRequiredKeyedService(typeof(IMarker), "a")).IsSameReferenceAs(marker);
    }

    /// <summary>
    /// 验证非键控宿主容器回退为空并如实抛缺服务异常
    /// </summary>
    [Test]
    public async Task GetKeyedService_PlainHost_ReturnsNullAndThrows()
    {
        var root = new PlainServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        await Assert.That(((IKeyedServiceProvider)provider).GetKeyedService(typeof(IMarker), "a")).IsNull();
        await Assert.That(() => provider.GetRequiredKeyedService(typeof(IMarker), "a")).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 任何服务都解析为空的假服务提供器
    /// </summary>
    /// <remarks>
    /// GetService 永远返回 null，模拟不带键控注册的普通宿主容器。
    /// 测试用它验证键控解析在普通容器上返回空，必取时抛缺服务异常。
    /// </remarks>
    private sealed class PlainServiceProvider : IServiceProvider
    {
        /// <inheritdoc />
        public object? GetService(Type serviceType) => null;
    }

    /// <summary>
    /// 键控服务共用的测试标记接口
    /// </summary>
    /// <remarks>
    /// KeyedA、KeyedB、HostMarker、PluginMarker 都实现它。
    /// 测试用它验证键控解析、复数服务聚合等场景按类型取到正确实现。
    /// </remarks>
    private interface IMarker;

    /// <summary>
    /// 键控标识 a 的测试实现
    /// </summary>
    /// <remarks>
    /// 按键 a 解析时应拿到它。
    /// </remarks>
    private sealed class KeyedA : IMarker;

    /// <summary>
    /// 键控标识 b 的测试实现
    /// </summary>
    /// <remarks>
    /// 按键 b 解析时应拿到它。
    /// </remarks>
    private sealed class KeyedB : IMarker;

    /// <summary>
    /// 验证服务提供器与服务提供器工厂语义
    /// </summary>
    [Test]
    public async Task GetService_ProviderAndScopeFactorySemantics()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        await Assert.That(provider.GetService(typeof(IServiceProvider))).IsSameReferenceAs(provider);
        await Assert.That(provider.GetService(typeof(IServiceScopeFactory))).IsSameReferenceAs(root.GetService(typeof(IServiceScopeFactory)));
        var exception = (await Assert.That(() => provider.GetService(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("serviceType");
    }

    /// <summary>
    /// 验证作用域服务按请求作用域复用并随请求释放
    /// </summary>
    [Test]
    public async Task ScopedService_LivesPerRequest_AndDisposes()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("demo", ServiceDescriptor.Scoped<IDisposableScoped, DisposableScoped>());
        var provider = new FurionRequestServiceProvider(root, registry);
        var first = (DisposableScoped)provider.GetService(typeof(IDisposableScoped))!;

        await Assert.That(provider.GetService(typeof(IDisposableScoped))).IsSameReferenceAs(first);
        provider.Dispose();
        await Assert.That(first.Disposed).IsTrue();
    }

    /// <summary>
    /// 并发首次解析只创建一个动态作用域
    /// </summary>
    [Test]
    public async Task GetService_ConcurrentFirstResolve_CreatesSingleScope()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("demo", ServiceDescriptor.Scoped<IDisposableScoped, DisposableScoped>());

        for (var round = 0; round < 20; round++)
        {
            using var provider = new FurionRequestServiceProvider(root, registry);
            var instances = new IDisposableScoped[32];
            await Parallel.ForAsync(0, instances.Length, (i, _) =>
            {
                instances[i] = (IDisposableScoped)provider.GetService(typeof(IDisposableScoped))!;
                return ValueTask.CompletedTask;
            });

            await Assert.That(instances.Distinct()).HasSingleItem();
        }
    }

    /// <summary>
    /// 同一插件的 Scoped 服务在两个并发请求中各为独立实例，并随各自请求释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentRequests_ResolveDistinctPluginScopedInstances(CancellationToken cancellationToken)
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("demo", ServiceDescriptor.Scoped<IDisposableScoped, DisposableScoped>());

        using var first = new FurionRequestServiceProvider(root, registry);
        using var second = new FurionRequestServiceProvider(root, registry);
        var firstTask = Task.Run(() => (DisposableScoped)first.GetService(typeof(IDisposableScoped))!);
        var secondTask = Task.Run(() => (DisposableScoped)second.GetService(typeof(IDisposableScoped))!);
        var instances = await Task.WhenAll(firstTask, secondTask).WaitAsync(cancellationToken);

        await Assert.That(instances[1]).IsNotSameReferenceAs(instances[0]);
        await Assert.That(first.GetService(typeof(IDisposableScoped))).IsSameReferenceAs(instances[0]);
        await Assert.That(second.GetService(typeof(IDisposableScoped))).IsSameReferenceAs(instances[1]);

        first.Dispose();
        await Assert.That(instances[0].Disposed).IsTrue();
        await Assert.That(instances[1].Disposed).IsFalse();

        second.Dispose();
        await Assert.That(instances[1].Disposed).IsTrue();
    }

    /// <summary>
    /// 验证复数服务聚合宿主与各插件请求作用域的实例
    /// </summary>
    [Test]
    public async Task GetService_Enumerable_MergesHostAndPluginServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IMarker, HostMarker>();
        var root = services.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("demo", ServiceDescriptor.Singleton<IMarker, PluginMarker>());
        using var provider = new FurionRequestServiceProvider(root, registry);

        var all = ((IEnumerable<IMarker>)provider.GetService(typeof(IEnumerable<IMarker>))!).ToList();

        await Assert.That(all).Contains(marker => marker is HostMarker);
        await Assert.That(all).Contains(marker => marker is PluginMarker);
    }

    /// <summary>
    /// 验证创建过程中发生释放时作用域最终仍被释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task DisposeDuringScopeCreation_StillDisposesScope(CancellationToken cancellationToken)
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        var creationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCreation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        registry.Register("demo", ServiceDescriptor.Scoped<IDisposableScoped, DisposableScoped>());
        var scope = new TrackingScope();
        var provider = new FurionRequestServiceProvider(root, registry, _ =>
        {
            creationStarted.TrySetResult();
            if (!releaseCreation.Task.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new InvalidOperationException("the test never released scope creation");
            }
            return scope;
        });

        var resolving = Task.Run(() => provider.GetService(typeof(IDisposableScoped)), cancellationToken);
        await creationStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        var disposing = Task.Run(provider.Dispose, cancellationToken);
        releaseCreation.TrySetResult();
        await Task.WhenAll(resolving, disposing).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(scope.Disposed).IsTrue().Because("the plugin request scope was created during dispose and never released.");
    }

    /// <summary>
    /// 验证重复释放只释放一次作用域
    /// </summary>
    [Test]
    public async Task Dispose_Repeated_ClearsScopeOnce()
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("demo", ServiceDescriptor.Scoped<IDisposableScoped, DisposableScoped>());
        var scope = new TrackingScope();
        var provider = new FurionRequestServiceProvider(root, registry, _ => scope);
        _ = provider.GetService(typeof(IDisposableScoped));

        provider.Dispose();
        provider.Dispose();

        await Assert.That(scope.DisposeCount).IsEqualTo(1);
    }

    /// <summary>
    /// 记录释放次数的测试作用域
    /// </summary>
    private sealed class TrackingScope : IServiceScope, IServiceProvider
    {
        /// <summary>
        /// 释放次数
        /// </summary>
        public int DisposeCount { get; private set; }

        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed => DisposeCount > 0;

        /// <inheritdoc />
        public IServiceProvider ServiceProvider => this;

        /// <inheritdoc />
        public object? GetService(Type serviceType) => null;

        /// <inheritdoc />
        public void Dispose() => DisposeCount++;
    }

    /// <summary>
    /// 注册在宿主容器里的复数服务实现
    /// </summary>
    /// <remarks>
    /// 测试用它验证请求级提供器把宿主与各插件的同类服务聚合成枚举时包含它。
    /// </remarks>
    private sealed class HostMarker : IMarker;

    /// <summary>
    /// 注册在插件名下的复数服务实现
    /// </summary>
    /// <remarks>
    /// 测试用它验证插件贡献的同类服务与宿主服务一起出现在枚举结果里。
    /// </remarks>
    private sealed class PluginMarker : IMarker;

    /// <summary>
    /// 可释放作用域服务的测试契约
    /// </summary>
    /// <remarks>
    /// 由 DisposableScoped 实现，注册为 scoped 服务。
    /// 测试用它验证同一请求内复用同一实例，请求结束时被释放。
    /// </remarks>
    private interface IDisposableScoped;

    /// <summary>
    /// 记录自己是否被释放的作用域服务假实现
    /// </summary>
    /// <remarks>
    /// Dispose 只把 Disposed 置为 true。
    /// 测试用它验证作用域服务按请求复用、随请求释放，以及并发请求拿到各自独立实例。
    /// </remarks>
    private sealed class DisposableScoped : IDisposableScoped, IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        public bool Disposed { get; private set; }

        /// <inheritdoc />
        public void Dispose() => Disposed = true;
    }
}
