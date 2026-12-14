// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Microsoft.Extensions.Caching.Memory;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 宿主内存缓存锚点与探针的测试
/// </summary>
/// <remarks>
/// 锚点删除插件键和插件值条目，保留宿主条目。
/// 探针只读报告同一批条目。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionMemoryCacheAnchorTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化宿主内存缓存测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionMemoryCacheAnchorTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证插件键值条目删除与宿主条目保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_RemovesPluginOwnedEntries_AndKeepsHostEntries(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("memory-cache-anchor", isCollectible: true);
        using var provider = new ServiceCollection().AddLogging().AddMemoryCache().BuildServiceProvider();
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var pluginInstance = Activator.CreateInstance(pluginType)!;
            var cache = provider.GetRequiredService<IMemoryCache>();
            cache.Set("host-entry", new object());
            cache.Set("plugin-type-key", pluginType);
            cache.Set(pluginType, "plugin-type-is-key");
            cache.Set("plugin-instance-value", pluginInstance);
            cache.Set(pluginInstance, "plugin-instance-is-key");

            var context = new FurionCacheEvictionContext("memory-cache-anchor", pluginAssembly, loadContext, provider);
            new FurionMemoryCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(cache.TryGetValue("host-entry", out _)).IsTrue();
            await Assert.That(cache.TryGetValue("plugin-type-key", out _)).IsFalse();
            await Assert.That(cache.TryGetValue(pluginType, out _)).IsFalse();
            await Assert.That(cache.TryGetValue("plugin-instance-value", out _)).IsFalse();
            await Assert.That(cache.TryGetValue(pluginInstance, out _)).IsFalse();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证探针报告插件值与锚点清理结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Probe_ReportsPluginValue_AndAnchorMakesItClean(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("memory-cache-probe", isCollectible: true);
        using var provider = new ServiceCollection().AddLogging().AddMemoryCache().BuildServiceProvider();
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var pluginInstance = Activator.CreateInstance(pluginType)!;
            var cache = provider.GetRequiredService<IMemoryCache>();
            cache.Set("plugin-value", pluginInstance);

            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);
            var probe = new FurionMemoryCacheResidueProbe(provider);
            var leak = probe.Inspect("memory-cache-probe", weakContext);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.MemoryCache);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains("Plugin.PluginDto");
            await Assert.That(cache.TryGetValue("plugin-value", out _)).IsTrue()
                .Because("the probe must not remove cache entries");

            var context = new FurionCacheEvictionContext("memory-cache-probe", pluginAssembly, loadContext, provider);
            new FurionMemoryCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(probe.Inspect("memory-cache-probe", weakContext)).IsNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证数组、列表和包装对象中的插件值清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProbeAndAnchor_RemoveWrappedPluginValues(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("memory-cache-wrapped", isCollectible: true);
        using var provider = new ServiceCollection().AddLogging().AddMemoryCache().BuildServiceProvider();
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var pluginInstance = Activator.CreateInstance(pluginType)!;
            var cache = provider.GetRequiredService<IMemoryCache>();
            cache.Set("array-entry", new object[] { pluginInstance });
            cache.Set("list-entry", new List<object> { pluginInstance });
            cache.Set("wrapper-entry", new PluginValueWrapper(pluginInstance));
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);
            var probe = new FurionMemoryCacheResidueProbe(provider);

            var leak = probe.Inspect("memory-cache-wrapped", weakContext);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.RetainedCount).IsEqualTo(3);
            var context = new FurionCacheEvictionContext("memory-cache-wrapped", pluginAssembly, loadContext, provider);
            new FurionMemoryCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(cache.TryGetValue("array-entry", out _)).IsFalse();
            await Assert.That(cache.TryGetValue("list-entry", out _)).IsFalse();
            await Assert.That(cache.TryGetValue("wrapper-entry", out _)).IsFalse();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 宿主包装对象
    /// </summary>
    /// <param name="value">缓存值</param>
    private sealed class PluginValueWrapper(object value)
    {
        /// <summary>
        /// 缓存值
        /// </summary>
        public object Value { get; } = value;
    }

    /// <summary>
    /// 验证宿主条目不被探针报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Probe_HostOnlyEntries_ReportsClean(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("memory-cache-clean", isCollectible: true);
        using var provider = new ServiceCollection().AddLogging().AddMemoryCache().BuildServiceProvider();
        try
        {
            _ = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var cache = provider.GetRequiredService<IMemoryCache>();
            cache.Set("host-entry", new object());
            var probe = new FurionMemoryCacheResidueProbe(provider);

            var leak = probe.Inspect("memory-cache-clean", new WeakReference<AssemblyLoadContext>(loadContext));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证锚点、探针与规则的宿主注册
    /// </summary>
    [Test]
    public async Task Host_RegistersMemoryCacheAnchorProbeAndRule()
    {
        using var app = TestHelpers.CreateApp();
        var anchors = app.App.Services.GetServices<IFurionCacheAnchor>();
        var probes = app.App.Services.GetServices<IFurionPluginResidueProbe>();

        await Assert.That(anchors.Any(static anchor => anchor is FurionMemoryCacheAnchor)).IsTrue();
        await Assert.That(probes.Select(static probe => probe.Source)).Contains(FurionPluginResidueSources.MemoryCache);
        await Assert.That(FurionCacheEvictionRules.All.Select(static rule => rule.Name))
            .Contains(FurionCacheEvictionRules.MemoryCache);
    }
}
