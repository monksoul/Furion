// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Collections.Concurrent;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 宿主实例缓存锚点与探针的测试
/// </summary>
/// <remarks>
/// 实例缓存是静态字段扫描够不到的一类钉住源。
/// 锚点只原地改写并发字典，普通字典由探针报告。
/// 归属判定以装载上下文为准。
/// </remarks>
public sealed class FurionHostCacheAnchorTests
{
    /// <summary>
    /// 验证锚点剔除归属被卸载装载上下文的并发字典条目并保留普通字典
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_RemovesConcurrentEntriesOwnedByTheContext_AndLeavesPlainDictionaryToTheProbe(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("host-cache-owned", isCollectible: true);
        using var provider = new ServiceCollection().AddSingleton<InstanceCacheHolder>().BuildServiceProvider();
        try
        {
            var holder = provider.GetRequiredService<InstanceCacheHolder>();
            var pluginAssembly = loadContext.LoadFromAssemblyPath(typeof(FurionHostCacheAnchorTests).Assembly.Location);
            var pluginType = FindPluginType(pluginAssembly);
            var pluginInstance = Activator.CreateInstance(pluginType)!;

            holder.ConcurrentCache[pluginType] = new object();
            holder.ConcurrentCache[typeof(string)] = new object();
            holder.ConcurrentCache["plugin-instance-key"] = pluginInstance;
            holder.ConcurrentCache[pluginInstance] = "plugin-owned-key";
            holder.ConcurrentCache["host-value"] = new InstanceCacheHolder();
            holder.PlainCache[pluginType] = new object();

            var context = new FurionCacheEvictionContext("host-cache-owned", pluginAssembly, loadContext, provider);
            new FurionHostCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(holder.ConcurrentCache.ContainsKey(pluginType)).IsFalse()
                .Because("The concurrent dictionary entry owned by the unloaded load context must be removed in place.");
            await Assert.That(holder.ConcurrentCache.ContainsKey(typeof(string))).IsTrue()
                .Because("Entries that do not belong to the unloaded load context must be kept.");
            await Assert.That(holder.ConcurrentCache.ContainsKey("plugin-instance-key")).IsFalse()
                .Because("A plugin instance stored as a dictionary value must be treated as owned.");
            await Assert.That(holder.ConcurrentCache.ContainsKey(pluginInstance)).IsFalse()
                .Because("A plugin instance used as a dictionary key must be treated as owned.");
            await Assert.That(holder.ConcurrentCache.ContainsKey("host-value")).IsTrue()
                .Because("Host entries that do not reference the plugin must be kept.");
            await Assert.That(holder.PlainCache.ContainsKey(pluginType)).IsTrue()
                .Because("A non-concurrent dictionary is never mutated; the host-caches probe reports it instead.");
            await Assert.That(context.Failures).IsNotEmpty()
                .Because("a plain dictionary still holds a plugin reference; the anchor must not claim success even though it deliberately does not mutate that dictionary.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证字典单例与宿主包装对象中的插件引用清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_DictionarySingleton_AndWrappedPluginValue_AreDetectedAndRemoved(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("host-cache-dictionary-singleton", isCollectible: true);
        var direct = new ConcurrentDictionary<object, object>();
        using var provider = new ServiceCollection()
            .AddSingleton(direct)
            .AddSingleton<InstanceCacheHolder>()
            .BuildServiceProvider();
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(typeof(FurionHostCacheAnchorTests).Assembly.Location);
            var pluginType = FindPluginType(pluginAssembly);
            var pluginInstance = Activator.CreateInstance(pluginType)!;
            direct[pluginType] = "owned-type";
            var holder = provider.GetRequiredService<InstanceCacheHolder>();
            holder.ConcurrentCache["wrapped"] = new ValueHolder(pluginInstance);
            var weakContext = new WeakReference<AssemblyLoadContext>(loadContext);
            var probe = new FurionHostCacheResidueProbe(provider);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = probe.Inspect("host-cache-dictionary-singleton", weakContext);

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Detail).Contains(nameof(InstanceCacheHolder.ConcurrentCache));

            var context = new FurionCacheEvictionContext(
                "host-cache-dictionary-singleton",
                pluginAssembly,
                loadContext,
                provider);
            new FurionHostCacheAnchor().Evict(context);

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(direct).IsEmpty();
            await Assert.That(holder.ConcurrentCache.ContainsKey("wrapped")).IsFalse();
            await Assert.That(probe.Inspect("host-cache-dictionary-singleton", weakContext)).IsNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证字符串键和插件实例值条目的探针报告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Probe_PlainDictionaryWithPluginValue_ReportsFieldName(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("host-cache-probe-value", isCollectible: true);
        using var provider = new ServiceCollection().AddSingleton<InstanceCacheHolder>().BuildServiceProvider();
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(typeof(FurionHostCacheAnchorTests).Assembly.Location);
            var pluginType = FindPluginType(pluginAssembly);
            var holder = provider.GetRequiredService<InstanceCacheHolder>();
            holder.PlainCache["plugin-value"] = Activator.CreateInstance(pluginType)!;

            var probe = new FurionHostCacheResidueProbe(provider);
            var leak = probe.Inspect("host-cache-probe-value", new WeakReference<AssemblyLoadContext>(loadContext));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Detail).Contains(nameof(InstanceCacheHolder.PlainCache));
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证探针报告普通字典仍然持有装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Probe_PlainDictionaryHoldsContext_ReportsFieldName(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("host-cache-probe", isCollectible: true);
        using var provider = new ServiceCollection().AddSingleton<InstanceCacheHolder>().BuildServiceProvider();
        try
        {
            var holder = provider.GetRequiredService<InstanceCacheHolder>();
            var pluginAssembly = loadContext.LoadFromAssemblyPath(typeof(FurionHostCacheAnchorTests).Assembly.Location);
            holder.PlainCache[FindPluginType(pluginAssembly)] = new object();

            var probe = new FurionHostCacheResidueProbe(provider);
            var leak = probe.Inspect("host-cache-probe", new WeakReference<AssemblyLoadContext>(loadContext));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.HostCaches);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains(nameof(InstanceCacheHolder.PlainCache));
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证没有归属条目时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Probe_NoOwnedEntry_ReportsNoLeak(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("host-cache-clean", isCollectible: true);
        using var provider = new ServiceCollection().AddSingleton<InstanceCacheHolder>().BuildServiceProvider();
        try
        {
            var holder = provider.GetRequiredService<InstanceCacheHolder>();
            loadContext.LoadFromAssemblyPath(typeof(FurionHostCacheAnchorTests).Assembly.Location);
            holder.PlainCache[typeof(string)] = new object();

            var probe = new FurionHostCacheResidueProbe(provider);
            var leak = probe.Inspect("host-cache-clean", new WeakReference<AssemblyLoadContext>(loadContext));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNull()
                .Because("A cache that holds no type of the unloaded load context is clean, not a suspected leak.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 从装载的副本里取归属装载上下文的类型
    /// </summary>
    /// <param name="assembly">装载上下文里的程序集副本</param>
    /// <returns>副本里的类型</returns>
    private static Type FindPluginType(Assembly assembly) =>
        assembly.GetTypes().First(static type => type.FullName?.Contains(nameof(FurionHostCacheAnchorTests), StringComparison.Ordinal) == true);

    /// <summary>
    /// 承载实例缓存的宿主单例
    /// </summary>
    /// <remarks>
    /// 字典放在字段上，遍历按字段读取。
    /// 实现 IDisposable 后由根作用域负责释放。
    /// </remarks>
    private sealed class InstanceCacheHolder : IDisposable
    {
        /// <summary>
        /// 并发字典缓存
        /// </summary>
        public readonly ConcurrentDictionary<object, object> ConcurrentCache = new();

        /// <summary>
        /// 普通字典缓存
        /// </summary>
        public readonly Dictionary<object, object> PlainCache = [];

        /// <inheritdoc />
        public void Dispose()
        {
            ConcurrentCache.Clear();
            PlainCache.Clear();
        }
    }

    /// <summary>
    /// 间接持有缓存值的宿主包装对象
    /// </summary>
    /// <param name="value">包装的值</param>
    private sealed class ValueHolder(object? value)
    {
        /// <summary>
        /// 被包装的值
        /// </summary>
        public object? Value { get; } = value;
    }
}
