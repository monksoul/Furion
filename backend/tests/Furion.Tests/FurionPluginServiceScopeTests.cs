// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Collections;

namespace Furion.Tests;

/// <summary>
/// 插件受限服务视图的根激活拦截测试集合
/// </summary>
/// <remarks>
/// 插件单例从根激活时拿不到宿主作用域服务。
/// 框架选项包装与普通服务使用同一套拦截规则。
/// 请求作用域激活时宿主选项快照仍可回退。
/// </remarks>
public sealed class FurionPluginServiceScopeTests
{
    /// <summary>
    /// 插件单例根激活期拿不到宿主根的框架选项快照
    /// </summary>
    [Test]
    public async Task SingletonActivation_IOptionsSnapshotOfFrameworkType_IsBlockedFromHostRoot()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddOptions();
        using var hostRoot = hostServices.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        var view = (FurionPluginServiceScope)registry.GetRootActivationView("singleton");
        var snapshotType = typeof(IOptionsSnapshot<MemoryCacheOptions>);

        await Assert.That(view.GetService(snapshotType)).IsNull();
        await Assert.That(view.IsService(snapshotType)).IsFalse();
    }

    /// <summary>
    /// 请求作用域激活期仍可回退宿主框架选项快照
    /// </summary>
    [Test]
    public async Task RequestActivation_IOptionsSnapshotOfFrameworkType_StillReadsHostValue()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddOptions();
        using var hostRoot = hostServices.BuildServiceProvider();
        using var own = new ServiceCollection().BuildServiceProvider();
        var view = new FurionPluginServiceScope("request", () => own, hostRoot);
        var snapshotType = typeof(IOptionsSnapshot<MemoryCacheOptions>);

        await Assert.That(view.GetService(snapshotType)).IsNotNull();
        await Assert.That(view.IsService(snapshotType)).IsTrue();
    }

    /// <summary>
    /// 复数服务没有任何可贡献来源时与解析结果一致
    /// </summary>
    /// <remarks>
    /// 来源含插件自有登记、宿主登记与跨插件提供方。
    /// 逐个来源单独构造受限视图，核对可解析判定与解析结果。
    /// </remarks>
    [Test]
    public async Task IsService_EnumerableWithoutAnyProvider_MatchesGetService()
    {
        using var emptyHost = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var emptyOwn = new ServiceCollection().BuildServiceProvider();
        var emptyView = new FurionPluginServiceScope("consumer", () => emptyOwn, emptyHost);
        await AssertEnumerableConsistency(emptyView, typeof(IEnumerable<IHostedService>));

        using var own = new ServiceCollection().AddSingleton<OwnPluginProbe>().BuildServiceProvider();
        var ownView = new FurionPluginServiceScope("consumer", () => own, emptyHost);
        await AssertEnumerableConsistency(ownView, typeof(IEnumerable<OwnPluginProbe>));

        using var hostWithService = new ServiceCollection().AddLogging().AddSingleton<IHostedService, HostedProbe>().BuildServiceProvider();
        var hostView = new FurionPluginServiceScope("consumer", () => emptyOwn, hostWithService);
        await AssertEnumerableConsistency(hostView, typeof(IEnumerable<IHostedService>));

        var crossView = new FurionPluginServiceScope("consumer", () => emptyOwn, emptyHost,
            crossPluginCanResolve: type => type == typeof(CrossPluginProbe),
            crossPluginResolveAll: (type, _) => type == typeof(CrossPluginProbe) ? new object[] { new CrossPluginProbe() } : Array.Empty<object>());
        await AssertEnumerableConsistency(crossView, typeof(IEnumerable<CrossPluginProbe>));

        var scopedHostServices = new ServiceCollection();
        scopedHostServices.AddOptions();
        using var scopedHost = scopedHostServices.BuildServiceProvider();
        var blockedView = new FurionPluginServiceScope("consumer", () => emptyOwn, scopedHost,
            blockHostScopedFallback: true,
            isHostScoped: new FurionHostServiceLifetimes(scopedHostServices).IsScoped);
        await AssertEnumerableConsistency(blockedView, typeof(IEnumerable<IOptionsSnapshot<MemoryCacheOptions>>));
    }

    /// <summary>
    /// 断言复数服务的可解析判定与解析结果一致
    /// </summary>
    /// <param name="view">受限服务视图</param>
    /// <param name="enumerableType">复数服务类型</param>
    /// <returns>完成断言的任务</returns>
    private static async Task AssertEnumerableConsistency(FurionPluginServiceScope view, Type enumerableType)
    {
        var resolved = view.GetService(enumerableType) as IEnumerable;
        var hasInstance = resolved is not null && resolved.GetEnumerator().MoveNext();
        await Assert.That(view.IsService(enumerableType)).IsEqualTo(hasInstance)
            .Because($"{enumerableType} must be reported as resolvable only when GetService yields at least one instance.");
    }

    /// <summary>
    /// 验证宿主机制面默认拒绝，平台服务授权不包含管理契约
    /// </summary>
    /// <remarks>
    /// 只放开宿主平台服务时仍不得解析 Hosting 程序集定义的机制面。
    /// 框架契约照常按平台服务授权放行。
    /// </remarks>
    [Test]
    public async Task AdministrationSurface_DeniedByDefault()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddSingleton<IFurionPluginCatalog>(new CatalogProbe());
        hostServices.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        using var host = hostServices.BuildServiceProvider();
        using var own = new ServiceCollection().BuildServiceProvider();
        var view = new FurionPluginServiceScope("root-frontend", () => own, host, grantHostPlatformServices: true);

        await Assert.That(view.GetService(typeof(IFurionPluginCatalog))).IsNull();
        await Assert.That(view.IsService(typeof(IFurionPluginCatalog))).IsFalse()
            .Because("hosting mechanism contracts must be denied to non-administration plugins");
        await Assert.That(view.IsService(typeof(IHttpContextAccessor))).IsTrue()
            .Because("granting host platform services must still allow framework contracts");
    }

    /// <summary>
    /// 插件包目录探针
    /// </summary>
    private sealed class CatalogProbe : IFurionPluginCatalog
    {
        /// <summary>
        /// 打开插件包
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>插件包流，探针恒为空</returns>
        public Task<Stream?> OpenPackageAsync(string pluginId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream?>(null);
    }

    /// <summary>
    /// 插件自有登记的服务探针
    /// </summary>
    private sealed class OwnPluginProbe;

    /// <summary>
    /// 跨插件提供方返回的服务探针
    /// </summary>
    private sealed class CrossPluginProbe;

    /// <summary>
    /// 宿主登记的后台服务探针
    /// </summary>
    private sealed class HostedProbe : IHostedService
    {
        /// <inheritdoc />
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
