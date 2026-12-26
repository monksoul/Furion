// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 进程级应用数据槽锚点与探针的测试
/// </summary>
/// <remarks>
/// 锚点只清值归属插件的槽位，宿主槽位保持不变。
/// 探针在锚点清理前报残留，清理后报干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionAppContextDataCacheAnchorTests
{
    /// <summary>
    /// 插件槽位名
    /// </summary>
    private const string PluginSlot = "Furion.Tests.AppContextData.Plugin";

    /// <summary>
    /// 宿主槽位名
    /// </summary>
    private const string HostSlot = "Furion.Tests.AppContextData.Host";

    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化应用数据槽锚点测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionAppContextDataCacheAnchorTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证锚点清掉插件槽位并保留宿主槽位
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_ClearsPluginSlot_AndKeepsHostSlot(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("app-context-anchor", isCollectible: true);
        var hostValue = new object();
        AppContext.SetData(HostSlot, hostValue);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            AppContext.SetData(PluginSlot, CreatePluginState(pluginAssembly));
            cancellationToken.ThrowIfCancellationRequested();

            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("app-context-anchor", pluginAssembly, loadContext, services);

            new FurionAppContextDataCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();
            await Assert.That(AppContext.GetData(PluginSlot)).IsNull()
                .Because("the slot of the unloaded plugin must no longer hold the plugin value");
            await Assert.That(AppContext.GetData(HostSlot)).IsSameReferenceAs(hostValue)
                .Because("a host slot must keep its value");
        }
        finally
        {
            AppContext.SetData(PluginSlot, null);
            AppContext.SetData(HostSlot, null);
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证插件没有槽位时锚点与探针都不报残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_WithoutPluginSlot_ReportsNothing(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("app-context-empty", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            cancellationToken.ThrowIfCancellationRequested();

            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("app-context-empty", pluginAssembly, loadContext, services);
            new FurionAppContextDataCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();

            var outcome = new FurionAppContextDataResidueProbe()
                .InspectOutcome("app-context-empty", new WeakReference<AssemblyLoadContext>(loadContext));
            await Assert.That(outcome.Status).IsEqualTo(FurionPluginResidueProbeStatus.Clean);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证探针在锚点清理前报残留、清理后报干净
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ReportsPluginSlot_UntilAnchorClearsIt(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("app-context-probe", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            AppContext.SetData(PluginSlot, CreatePluginState(pluginAssembly));
            cancellationToken.ThrowIfCancellationRequested();

            var reference = new WeakReference<AssemblyLoadContext>(loadContext);
            var leak = new FurionAppContextDataResidueProbe().Inspect("app-context-probe", reference);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.AppContextData);
            await Assert.That(leak.RetainedCount).IsEqualTo(1);
            await Assert.That(leak.Detail).Contains(PluginSlot);

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionAppContextDataCacheAnchor()
                .Evict(new FurionCacheEvictionContext("app-context-probe", pluginAssembly, loadContext, services));
            cancellationToken.ThrowIfCancellationRequested();

            var outcome = new FurionAppContextDataResidueProbe().InspectOutcome("app-context-probe", reference);
            await Assert.That(outcome.Status).IsEqualTo(FurionPluginResidueProbeStatus.Clean);
        }
        finally
        {
            AppContext.SetData(PluginSlot, null);
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证应用域写入的槽位与锚点清的是同一个存储
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_ClearsSlotWrittenThroughAppDomain(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("app-domain-slot", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            AppDomain.CurrentDomain.SetData(PluginSlot, CreatePluginState(pluginAssembly));
            cancellationToken.ThrowIfCancellationRequested();

            using var services = new ServiceCollection().BuildServiceProvider();
            new FurionAppContextDataCacheAnchor()
                .Evict(new FurionCacheEvictionContext("app-domain-slot", pluginAssembly, loadContext, services));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(AppDomain.CurrentDomain.GetData(PluginSlot)).IsNull()
                .Because("the slot written through the application domain must be cleared by the same anchor");
        }
        finally
        {
            AppContext.SetData(PluginSlot, null);
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 在插件程序集里创建插件实例
    /// </summary>
    /// <param name="pluginAssembly">插件程序集</param>
    /// <returns>插件实例</returns>
    private static object CreatePluginState(Assembly pluginAssembly)
    {
        var stateType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        return Activator.CreateInstance(stateType)!;
    }
}
