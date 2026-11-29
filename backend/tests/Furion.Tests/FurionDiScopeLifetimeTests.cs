// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.DependencyInjection;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 检查插件依赖注入环境的 provider 三态模型与键控对称回落
/// </summary>
/// <remarks>
/// 三态指根 provider、请求 provider 与激活现场 provider。
/// 按消费方隔离的单例只锚消费方根，不捕获请求作用域。
/// 请求作用域激活时宿主回退取当前请求宿主 provider，根激活硬拒绝宿主作用域捕获。
/// </remarks>
public sealed class FurionDiScopeLifetimeTests
{
    /// <summary>
    /// 按消费方隔离工厂只收到插件服务视图，视图可解析框架生态服务且不等于消费方根容器
    /// </summary>
    [Test]
    public async Task PerConsumer_ConsumerView_IsPluginView_DistinctFromRoot()
    {
        var configuration = new ConfigurationManager();
        using var hostRoot = new ServiceCollection().AddSingleton<IConfiguration>(configuration).BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        var consumerRoot = registry.GetPluginProvider("consumer");

        IServiceProvider? captured = null;
        registry.Register("owner", new FurionPerConsumerRegistration(typeof(IPerConsumerService), ctx =>
        {
            captured = ctx.ConsumerView;
            return new PerConsumerService();
        }));
        var resolver = new FurionCrossPluginResolver(registry);
        using var requestScope = consumerRoot.CreateScope();
        var view = new FurionPluginServiceScope("consumer", () => requestScope.ServiceProvider, hostRoot,
            crossPluginResolver: resolver.Resolve);

        await Assert.That(view.GetService(typeof(IPerConsumerService))).IsTypeOf<PerConsumerService>();

        await Assert.That(captured).IsTypeOf<FurionPluginServiceScope>();
        await Assert.That(captured).IsNotSameReferenceAs(consumerRoot);
        await Assert.That(captured!.GetService(typeof(IConfiguration))).IsSameReferenceAs(configuration);
    }

    /// <summary>
    /// 并发首次解析同一按消费方单例，未被采纳的副本被释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PerConsumer_ConcurrentLostCopy_IsDisposed(CancellationToken cancellationToken)
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        var consumerRoot = registry.GetPluginProvider("consumer");

        var createdCount = 0;
        var disposedCount = 0;
        using var firstTwoEntered = new CountdownEvent(2);
        registry.Register("owner", new FurionPerConsumerRegistration(typeof(IPerConsumerService), _ =>
        {
            var ordinal = Interlocked.Increment(ref createdCount);
            if (ordinal <= 2)
            {
                firstTwoEntered.Signal();
                if (!firstTwoEntered.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new InvalidOperationException("two concurrent first resolutions did not reach the factory together");
                }
            }

            return new CountingPerConsumer(() => Interlocked.Increment(ref disposedCount));
        }));
        var resolver = new FurionCrossPluginResolver(registry);

        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ =>
            Task.Run(() => resolver.Resolve(typeof(IPerConsumerService), "consumer"), cancellationToken)))
            .WaitAsync(cancellationToken);

        foreach (var result in results)
        {
            await Assert.That(result!.Instance).IsSameReferenceAs(results[0]!.Instance);
        }
        var created = Volatile.Read(ref createdCount);
        var disposed = Volatile.Read(ref disposedCount);
        await Assert.That(created >= 2).IsTrue().Because("the concurrent lost-copy path must actually execute at least twice");
        await Assert.That(disposed).IsEqualTo(created - 1);
    }

    /// <summary>
    /// 请求内插件作用域服务依赖宿主作用域服务，每请求拿到不同实例
    /// </summary>
    [Test]
    public async Task RequestPluginScoped_DependsOnHostScoped_GetsPerRequestInstance()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<HostScoped>();
        using var hostRoot = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("consumer", ServiceDescriptor.Scoped<IPluginScoped, PluginScoped>());
        registry.SetHostPlatformAccess("consumer", true);

        HostScoped firstHost;
        using (var hostScope = hostRoot.CreateScope())
        {
            var requestProvider = new FurionRequestServiceProvider(hostScope.ServiceProvider, registry);
            var first = (PluginScoped)requestProvider.GetService(typeof(IPluginScoped))!;
            firstHost = first.HostScoped;
        }

        using (var hostScope = hostRoot.CreateScope())
        {
            var requestProvider = new FurionRequestServiceProvider(hostScope.ServiceProvider, registry);
            var second = (PluginScoped)requestProvider.GetService(typeof(IPluginScoped))!;
            await Assert.That(second.HostScoped).IsNotSameReferenceAs(firstHost);
        }
    }

    /// <summary>
    /// 根激活捕获宿主作用域服务硬失败
    /// </summary>
    [Test]
    public async Task RootActivation_HostScopedDependency_IsBlocked()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<HostScoped>();
        using var hostRoot = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("consumer", ServiceDescriptor.Singleton<IPluginRoot, PluginRootNeedingHostScoped>());

        var exception = (await Assert.That(() => registry.GetPluginProvider("consumer").GetService(typeof(IPluginRoot))).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception).IsNotNull();
    }

    /// <summary>
    /// 真实 AddFurion 装配下，晚注册的宿主作用域服务同样被根激活拦下
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProductionWiring_HostScopedDependency_IsBlocked(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configureServices: services => services.AddScoped<Stream>(static _ => new MemoryStream()));
        var registry = furionApp.App.Services.GetRequiredService<FurionDynamicServiceRegistry>();
        registry.Register("production-wiring", ServiceDescriptor.Singleton<IPluginRoot, PluginRootNeedingStream>());

        await Assert.That(() => registry.GetPluginProvider("production-wiring").GetService(typeof(IPluginRoot)))
            .ThrowsExactly<FurionPluginOperationException>();
    }

    /// <summary>
    /// 插件键控服务经请求 provider 可达，与非键控一致
    /// </summary>
    [Test]
    public async Task RequestKeyedPluginService_IsReachable()
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        registry.Register("consumer", ServiceDescriptor.KeyedSingleton<IKeyedContract, KeyedContract>("alpha"));

        using var hostScope = hostRoot.CreateScope();
        var requestProvider = new FurionRequestServiceProvider(hostScope.ServiceProvider, registry);

        var resolved = ((IKeyedServiceProvider)requestProvider).GetKeyedService(typeof(IKeyedContract), "alpha");

        await Assert.That(resolved).IsTypeOf<KeyedContract>();
    }

    /// <summary>
    /// 懒加载插件单例即使在请求作用域首次构造，也不得捕获宿主作用域服务
    /// </summary>
    /// <remarks>
    /// 宿主作用域依赖取自非 Furion 命名程序集，模拟宿主应用登记的请求级服务。
    /// </remarks>
    [Test]
    public async Task LazySingleton_FirstResolvedInRequest_DoesNotCaptureHostScoped()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<Stream>(static _ => new MemoryStream());
        using var hostRoot = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("consumer", ServiceDescriptor.Singleton<IPluginRoot, PluginRootNeedingStream>());

        using var hostScope = hostRoot.CreateScope();
        var requestProvider = new FurionRequestServiceProvider(hostScope.ServiceProvider, registry);
        try
        {
            await Assert.That(() => requestProvider.GetService(typeof(IPluginRoot))).ThrowsExactly<FurionPluginOperationException>();
        }
        finally
        {
            requestProvider.Dispose();
        }
    }

    /// <summary>
    /// 请求桥按键解析复数服务时，宿主实例在前、插件实例在后，插件键控实例必须并入
    /// </summary>
    [Test]
    public async Task RequestKeyedPluginServices_PluralEnumerable_MergesHostAndPlugin()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddKeyedSingleton<IKeyedContract, HostKeyedContract>("alpha");
        using var hostRoot = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        registry.Register("provider", ServiceDescriptor.KeyedSingleton(typeof(IKeyedContract), "alpha", typeof(KeyedContractA)));
        registry.Register("provider", ServiceDescriptor.KeyedSingleton(typeof(IKeyedContract), "alpha", typeof(KeyedContractB)));

        using var hostScope = hostRoot.CreateScope();
        var requestProvider = new FurionRequestServiceProvider(hostScope.ServiceProvider, registry);
        try
        {
            var resolved = (IEnumerable<IKeyedContract>)requestProvider.GetKeyedService(typeof(IEnumerable<IKeyedContract>), "alpha")!;
            var list = resolved.ToArray();

            await Assert.That(list).Count().IsEqualTo(3);
            await Assert.That(list[0]).IsTypeOf<HostKeyedContract>();
            await Assert.That(list).Contains(item => item is KeyedContractA);
            await Assert.That(list).Contains(item => item is KeyedContractB);
        }
        finally
        {
            requestProvider.Dispose();
        }
    }

    /// <summary>
    /// 按消费方隔离的测试服务契约
    /// </summary>
    private interface IPerConsumerService;

    /// <summary>
    /// 按消费方隔离的测试服务实例
    /// </summary>
    private sealed class PerConsumerService : IPerConsumerService;

    /// <summary>
    /// 记录释放次数的按消费方测试实例
    /// </summary>
    /// <param name="onDispose">释放时调用的回调</param>
    private sealed class CountingPerConsumer(Action onDispose) : IPerConsumerService, IDisposable
    {
        /// <summary>
        /// 释放时回调计数
        /// </summary>
        public void Dispose() => onDispose();
    }

    /// <summary>
    /// 宿主作用域测试服务
    /// </summary>
    private sealed class HostScoped;

    /// <summary>
    /// 插件作用域测试服务契约
    /// </summary>
    private interface IPluginScoped;

    /// <summary>
    /// 依赖宿主作用域服务的插件作用域实例
    /// </summary>
    /// <param name="hostScoped">宿主作用域服务</param>
    private sealed class PluginScoped(HostScoped hostScoped) : IPluginScoped
    {
        /// <summary>
        /// 宿主作用域服务实例
        /// </summary>
        public HostScoped HostScoped { get; } = hostScoped;
    }

    /// <summary>
    /// 插件根激活测试服务契约
    /// </summary>
    private interface IPluginRoot;

    /// <summary>
    /// 根激活时依赖宿主作用域服务的实例
    /// </summary>
    /// <param name="hostScoped">宿主作用域服务</param>
    private sealed class PluginRootNeedingHostScoped(HostScoped hostScoped) : IPluginRoot
    {
        /// <summary>
        /// 宿主作用域服务实例
        /// </summary>
        public HostScoped HostScoped { get; } = hostScoped;
    }

    /// <summary>
    /// 请求期首构时依赖宿主作用域流的单例
    /// </summary>
    /// <param name="stream">宿主作用域流</param>
    private sealed class PluginRootNeedingStream(Stream stream) : IPluginRoot
    {
        /// <summary>
        /// 宿主作用域流实例
        /// </summary>
        public Stream Stream { get; } = stream;
    }

    /// <summary>
    /// 开放泛型作用域注册按关闭类型判为作用域
    /// </summary>
    [Test]
    public async Task HostServiceLifetimes_OpenGenericScoped_IsScoped()
    {
        var services = new ServiceCollection();
        services.AddScoped(typeof(IOpenScoped<>), typeof(OpenScoped<>));
        var lifetimes = new FurionHostServiceLifetimes(services);

        await Assert.That(lifetimes.IsScoped(typeof(IOpenScoped<int>))).IsTrue();
    }

    /// <summary>
    /// 插件键控测试服务契约
    /// </summary>
    private interface IKeyedContract;

    /// <summary>
    /// 开放泛型作用域契约
    /// </summary>
    /// <typeparam name="T">泛型参数</typeparam>
    private interface IOpenScoped<T>;

    /// <summary>
    /// 开放泛型作用域实现
    /// </summary>
    /// <typeparam name="T">泛型参数</typeparam>
    private sealed class OpenScoped<T> : IOpenScoped<T>;

    /// <summary>
    /// 插件键控测试服务实例
    /// </summary>
    private sealed class KeyedContract : IKeyedContract;

    /// <summary>
    /// 宿主键控测试服务实例
    /// </summary>
    private sealed class HostKeyedContract : IKeyedContract;

    /// <summary>
    /// 插件键控测试服务实例甲
    /// </summary>
    private sealed class KeyedContractA : IKeyedContract;

    /// <summary>
    /// 插件键控测试服务实例乙
    /// </summary>
    private sealed class KeyedContractB : IKeyedContract;
}
