// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 检查动态注册的契约在跨插件解析时按生存期规则放行或拒绝
/// </summary>
/// <remarks>
/// 契约指插件之间约定好的接口，只认接口不认实现。
/// 生存期指注册时选定的实例复用范围，分单例、作用域与瞬态三种。
/// 单例契约跨插件解析时各消费方共用提供方实例，不复制。
/// 作用域与瞬态契约跨插件解析必须失败，并给出冻结错误码。
/// 同一契约由多个插件提供时按冻结错误码拒绝单实例解析，聚合解析仍返回全部实例。
/// 冻结错误码指登记后只增不改的稳定错误码。
/// 提供方插件卸载后，动态契约解析不到任何实例。
/// </remarks>
public sealed class FurionCrossPluginResolverTests
{
    /// <summary>
    /// 跨插件非单例动态契约冻结错误码
    /// </summary>
    private const string LifetimeUnsupportedCode = "plugin.cross_plugin_lifetime_unsupported";

    /// <summary>
    /// 跨插件动态契约多提供方冻结错误码
    /// </summary>
    private const string AmbiguousCode = "plugin.cross_plugin_ambiguous";

    /// <summary>
    /// 验证单例动态契约可跨插件解析且各消费方共用提供方实例
    /// </summary>
    [Test]
    public async Task Resolve_SingletonDynamic_IsSharedAcrossConsumers()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Singleton<ISharedContract, SharedContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        var first = resolver.Resolve(typeof(ISharedContract), "consumer-a");
        var second = resolver.Resolve(typeof(ISharedContract), "consumer-b");

        await Assert.That(first).IsNotNull();
        await Assert.That(first!.Instance).IsTypeOf<SharedContract>();
        await Assert.That(second).IsNotNull();
        await Assert.That(second!.Instance).IsSameReferenceAs(first.Instance);
        await Assert.That(resolver.CanResolve(typeof(ISharedContract))).IsTrue();
        await Assert.That(resolver.CanResolve(typeof(IScopedContract))).IsFalse();
    }

    /// <summary>
    /// 验证作用域动态契约跨插件解析给出冻结异常
    /// </summary>
    [Test]
    public async Task Resolve_ScopedDynamic_ThrowsFrozenCode()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Scoped<IScopedContract, ScopedContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        var exception = (await Assert.That(() => resolver.Resolve(typeof(IScopedContract), "consumer")).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(LifetimeUnsupportedCode);
        await Assert.That(exception.Message).Contains("Scoped");
    }

    /// <summary>
    /// 验证瞬态动态契约跨插件解析给出冻结异常
    /// </summary>
    [Test]
    public async Task Resolve_TransientDynamic_ThrowsFrozenCode()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Transient<ITransientContract, TransientContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        var exception = (await Assert.That(() => resolver.Resolve(typeof(ITransientContract), "consumer")).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(LifetimeUnsupportedCode);
        await Assert.That(exception.Message).Contains("Transient");
    }

    /// <summary>
    /// 验证同一动态契约由多个插件提供时单实例解析给出冻结异常且聚合解析取到全部实例
    /// </summary>
    /// <remarks>
    /// 多个提供方都能提供同一契约时无法判定消费方要哪一份。
    /// 单实例解析按冻结错误码拒绝。
    /// 聚合解析保持原语义，按归属登记顺序返回全部实例。
    /// </remarks>
    [Test]
    public async Task Resolve_MultipleProviders_ThrowsStableCode()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner-a", ServiceDescriptor.Singleton<ISharedContract, SharedContract>());
        registry.Register("owner-b", ServiceDescriptor.Singleton<ISharedContract, SharedContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        var exception = (await Assert.That(() => resolver.Resolve(typeof(ISharedContract), "consumer")).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(AmbiguousCode);
        await Assert.That(exception.Message).Contains("owner-a");
        await Assert.That(exception.Message).Contains("owner-b");

        var all = resolver.ResolveAll(typeof(ISharedContract), "consumer").ToArray();
        await Assert.That(all.Length).IsEqualTo(2);
        await Assert.That(all).All(instance => instance is SharedContract);
    }

    /// <summary>
    /// 验证作用域动态契约只在提供方自有作用域内可解析
    /// </summary>
    [Test]
    public async Task Resolve_ScopedDynamic_IsResolvableOnlyInOwnerScope()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Scoped<IScopedContract, ScopedContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        using (var ownerScope = registry.CreatePluginScope("owner"))
        {
            await Assert.That(ownerScope.ServiceProvider.GetService(typeof(IScopedContract))).IsTypeOf<ScopedContract>();
        }

        await Assert.That(() => resolver.Resolve(typeof(IScopedContract), "consumer")).ThrowsExactly<FurionPluginOperationException>();
    }

    /// <summary>
    /// 验证提供方卸载后跨插件解析不再返回实例
    /// </summary>
    [Test]
    public async Task Resolve_RemovedOwner_ReturnsNoInstance()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Singleton<ISharedContract, SharedContract>());
        var resolver = new FurionCrossPluginResolver(registry);
        await Assert.That(resolver.Resolve(typeof(ISharedContract), "consumer")).IsNotNull();

        await Assert.That(registry.RemovePlugin("owner")).IsTrue();

        var afterRemoval = resolver.Resolve(typeof(ISharedContract), "consumer");
        await Assert.That(afterRemoval is null || afterRemoval.Instance is null).IsTrue().Because("Removing the owner plugin must not leave a resolvable dynamic contract instance.");
    }

    /// <summary>
    /// 验证消费方受限视图解析跨插件动态契约遵循同一生存期边界
    /// </summary>
    [Test]
    public async Task PluginServiceView_ResolvesSingletonAndRejectsScoped()
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Singleton<ISharedContract, SharedContract>());
        registry.Register("owner", ServiceDescriptor.Scoped<IScopedContract, ScopedContract>());
        var resolver = new FurionCrossPluginResolver(registry);
        var view = new FurionPluginServiceScope("consumer", () => consumer, consumer, crossPluginResolver: resolver.Resolve);

        await Assert.That(view.GetService(typeof(ISharedContract))).IsTypeOf<SharedContract>();

        var exception = (await Assert.That(() => view.GetService(typeof(IScopedContract))).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo(LifetimeUnsupportedCode);
    }

    /// <summary>
    /// 验证并发跨插件解析保持单例共享不变且作用域解析稳定失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Resolve_Concurrent_KeepsSingletonSharingAndScopedBoundary(CancellationToken cancellationToken)
    {
        using var consumer = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        registry.Register("owner", ServiceDescriptor.Singleton<ISharedContract, SharedContract>());
        registry.Register("owner", ServiceDescriptor.Scoped<IScopedContract, ScopedContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        var shared = await Task.WhenAll(Enumerable.Range(0, 32).Select(index =>
            Task.Run(() => resolver.Resolve(typeof(ISharedContract), "consumer-" + index), cancellationToken)))
            .WaitAsync(cancellationToken);
        foreach (var result in shared)
        {
            await Assert.That(result!.Instance).IsSameReferenceAs(shared[0]!.Instance);
        }

        var codes = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ =>
            Task.Run(() =>
            {
                try
                {
                    resolver.Resolve(typeof(IScopedContract), "consumer");
                    return null;
                }
                catch (FurionPluginOperationException exception)
                {
                    return exception.Code;
                }
            }, cancellationToken)))
            .WaitAsync(cancellationToken);
        await Assert.That(codes).All(code => code == LifetimeUnsupportedCode);
    }

    /// <summary>
    /// 验证复数能力探测只查跨插件登记，不实例化提供方服务
    /// </summary>
    /// <remarks>
    /// 能力探测必须只看登记，实例化会触发提供方副作用甚至激活失败。
    /// </remarks>
    [Test]
    public async Task Probe_DoesNotInstantiateProviderService()
    {
        using var own = new ServiceCollection().BuildServiceProvider();
        using var host = new ServiceCollection().BuildServiceProvider();
        var instantiated = 0;
        var view = new FurionPluginServiceScope("consumer", () => own, host,
            crossPluginCanResolve: type => type == typeof(ISharedContract),
            crossPluginResolveAll: (type, _) =>
            {
                Interlocked.Increment(ref instantiated);
                return type == typeof(ISharedContract) ? [new SharedContract()] : [];
            });

        await Assert.That(view.IsService(typeof(IEnumerable<ISharedContract>))).IsTrue();
        await Assert.That(Volatile.Read(ref instantiated)).IsEqualTo(0)
            .Because("capability probing must only check cross-plugin registration, never instantiate provider services");
    }

    /// <summary>
    /// 跨插件共用的单例契约接口
    /// </summary>
    /// <remarks>
    /// 契约指插件间约定的接口，只认接口不认实现。
    /// 注册为单例后各消费方拿到同一个实例。
    /// </remarks>
    private interface ISharedContract;

    /// <summary>
    /// 单例契约的空实现类
    /// </summary>
    /// <remarks>
    /// 只为测试提供可实例化对象，不实现任何成员。
    /// 每次解析都返回同一个对象。
    /// </remarks>
    private sealed class SharedContract : ISharedContract;

    /// <summary>
    /// 作用域契约接口
    /// </summary>
    /// <remarks>
    /// 作用域指一次请求内共享、请求结束即释放的容器范围。
    /// 注册为作用域后跨插件解析必须失败。
    /// </remarks>
    private interface IScopedContract;

    /// <summary>
    /// 作用域契约的空实现类
    /// </summary>
    /// <remarks>
    /// 只为测试提供可实例化对象，不实现任何成员。
    /// 跨插件解析本类型必须失败。
    /// </remarks>
    private sealed class ScopedContract : IScopedContract;

    /// <summary>
    /// 瞬态契约接口
    /// </summary>
    /// <remarks>
    /// 瞬态指每次解析都新建一个实例。
    /// 注册为瞬态后跨插件解析必须失败。
    /// </remarks>
    private interface ITransientContract;

    /// <summary>
    /// 瞬态契约的空实现类
    /// </summary>
    /// <remarks>
    /// 只为测试提供可实例化对象，不实现任何成员。
    /// 跨插件解析本类型必须失败。
    /// </remarks>
    private sealed class TransientContract : ITransientContract;
}
