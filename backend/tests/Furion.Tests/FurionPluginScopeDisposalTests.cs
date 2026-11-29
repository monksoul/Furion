// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件作用域释放顺序测试
/// </summary>
/// <remarks>
/// 插件自有容器注销时按创建逆序释放实例，同时实现两种释放接口时优先异步释放。
/// 隔离的容器保留实例，不执行释放。
/// </remarks>
public sealed class FurionPluginScopeDisposalTests
{
    /// <summary>
    /// 注销插件容器按创建逆序释放，异步释放优先
    /// </summary>
    [Test]
    public async Task RemovePlugin_ReleasesInstancesInReverseCreationOrder_PreferringAsyncDisposal()
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        var log = new List<string>();
        registry.Register("owner", ServiceDescriptor.Singleton(typeof(IFirstResource), _ => new SyncResource("first", log)));
        registry.Register("owner", ServiceDescriptor.Singleton(typeof(ISecondResource), _ => new AsyncResource("second", log)));
        registry.Register("owner", ServiceDescriptor.Singleton(typeof(IThirdResource), _ => new SyncResource("third", log)));

        var provider = registry.GetPluginProvider("owner");
        await Assert.That(provider.GetService(typeof(IFirstResource))).IsNotNull();
        await Assert.That(provider.GetService(typeof(ISecondResource))).IsNotNull();
        await Assert.That(provider.GetService(typeof(IThirdResource))).IsNotNull();
        await Assert.That(log).IsEmpty();

        await Assert.That(registry.RemovePlugin("owner")).IsTrue();
        await Assert.That(log).IsEquivalentTo(["sync:third", "async:second", "sync:first"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 隔离插件容器保留实例不释放
    /// </summary>
    [Test]
    public async Task QuarantinePlugin_KeepsInstancesUndisposed()
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        var log = new List<string>();
        registry.Register("owner", ServiceDescriptor.Singleton(typeof(IFirstResource), _ => new SyncResource("first", log)));
        await Assert.That(registry.GetPluginProvider("owner").GetService(typeof(IFirstResource))).IsNotNull();

        await Assert.That(registry.Quarantine("owner")).IsTrue();
        await Assert.That(log).IsEmpty();
    }

    /// <summary>
    /// 隔离后的容器在最末次注销时统一释放，不因隔离而泄漏
    /// </summary>
    /// <remarks>
    /// 隔离时不能当场释放，插件代码可能仍在运行。
    /// 容器必须留到卸载或停机，否则容器里的单例永远等不到释放。
    /// </remarks>
    [Test]
    public async Task QuarantinePlugin_ContainerReleasedOnLaterRemove()
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        var log = new List<string>();
        registry.Register("owner", ServiceDescriptor.Singleton(typeof(IFirstResource), _ => new SyncResource("first", log)));
        await Assert.That(registry.GetPluginProvider("owner").GetService(typeof(IFirstResource))).IsNotNull();

        await Assert.That(registry.Quarantine("owner")).IsTrue();
        await Assert.That(log).IsEmpty();

        registry.RemovePlugin("owner");

        await Assert.That(log).IsEquivalentTo(["sync:first"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 已释放的插件容器解析服务时必须暴露异常，不能静默回退宿主
    /// </summary>
    [Test]
    public async Task DisposedContainer_GetService_Throws()
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var disposed = new ServiceCollection().BuildServiceProvider();
        disposed.Dispose();
        var view = new FurionPluginServiceScope("disposed", () => disposed, hostRoot);

        await Assert.That(() => view.GetService(typeof(IFirstResource))).ThrowsExactly<ObjectDisposedException>();
    }

    /// <summary>
    /// 插件视图新建的作用域按创建逆序释放
    /// </summary>
    [Test]
    public async Task PluginViewCreateScope_ReleasesScopedInstancesInReverseCreationOrder()
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        var log = new List<string>();
        registry.Register("consumer", ServiceDescriptor.Scoped(typeof(IFirstResource), _ => new SyncResource("first", log)));
        registry.Register("consumer", ServiceDescriptor.Scoped(typeof(ISecondResource), _ => new AsyncResource("second", log)));
        var view = new FurionPluginServiceScope("consumer", () => registry.GetPluginProvider("consumer"), hostRoot);
        var scopeFactory = (await Assert.That(view.GetService(typeof(IServiceScopeFactory))).IsAssignableTo<IServiceScopeFactory>())!;

        using (var scope = scopeFactory.CreateScope())
        {
            await Assert.That(scope.ServiceProvider.GetService(typeof(IFirstResource))).IsNotNull();
            await Assert.That(scope.ServiceProvider.GetService(typeof(ISecondResource))).IsNotNull();
            await Assert.That(log).IsEmpty();
        }

        await Assert.That(log).IsEquivalentTo(["sync:second", "sync:first"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证请求级释放限时独立于停止限时，并按该限时放弃挂死的释放
    /// </summary>
    /// <remarks>
    /// 本用例覆盖两件可观测事实，一是默认值必须比停止限时更紧，二是机制按传入限时放弃挂死释放。
    /// </remarks>
    [Test]
    public async Task RequestDisposeTimeout_IsTighterThanShutdown_AndBoundsDisposal()
    {
        var defaults = new FurionPluginHostOptions();
        await Assert.That(defaults.RequestDisposeTimeout).IsEqualTo(FurionDefaults.PluginRequestDisposeTimeout);
        await Assert.That(defaults.RequestDisposeTimeout < defaults.ShutdownTimeout).IsTrue()
            .Because("The request-tail disposal budget must be tighter than the plugin stop budget.");

        var invalid = new FurionPluginHostOptions { RequestDisposeTimeout = TimeSpan.Zero };
        await Assert.That(() => invalid.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();

        var options = new FurionPluginHostOptions { RequestDisposeTimeout = TimeSpan.FromMilliseconds(200) };
        var resource = new FurionGuardedDisposableResource(new HangingAsyncResource(), "scope-budget", options.RequestDisposeTimeout, NullLogger.Instance, TimeProvider.System);
        var started = Stopwatch.GetTimestamp();
        await resource.DisposeAsync();
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(elapsed < TimeSpan.FromSeconds(2)).IsTrue().Because($"A hanging request-scope disposal must be abandoned within the request budget, but took {elapsed}.");
    }

    /// <summary>
    /// 释放永不结束的异步资源
    /// </summary>
    private sealed class HangingAsyncResource : IAsyncDisposable
    {
        /// <inheritdoc />
        public async ValueTask DisposeAsync() => await Task.Delay(Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// 第一类探针契约
    /// </summary>
    private interface IFirstResource;

    /// <summary>
    /// 第二类探针契约
    /// </summary>
    private interface ISecondResource;

    /// <summary>
    /// 第三类探针契约
    /// </summary>
    private interface IThirdResource;

    /// <summary>
    /// 只实现同步释放的探针资源
    /// </summary>
    /// <param name="name">资源名</param>
    /// <param name="log">释放日志</param>
    private sealed class SyncResource(string name, List<string> log) : IFirstResource, IThirdResource, IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            lock (log)
            {
                log.Add("sync:" + name);
            }
        }
    }

    /// <summary>
    /// 同时实现同步与异步释放的探针资源
    /// </summary>
    /// <param name="name">资源名</param>
    /// <param name="log">释放日志</param>
    private sealed class AsyncResource(string name, List<string> log) : ISecondResource, IDisposable, IAsyncDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            lock (log)
            {
                log.Add("sync:" + name);
            }
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            lock (log)
            {
                log.Add("async:" + name);
            }

            return ValueTask.CompletedTask;
        }
    }
}
