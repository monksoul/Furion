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

            holder.ConcurrentCache[pluginType] = new object();
            holder.ConcurrentCache[typeof(string)] = new object();
            holder.PlainCache[pluginType] = new object();

            var context = new FurionCacheEvictionContext("host-cache-owned", pluginAssembly, loadContext, provider);
            new FurionHostCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(holder.ConcurrentCache.ContainsKey(pluginType)).IsFalse()
                .Because("The concurrent dictionary entry owned by the unloaded load context must be removed in place.");
            await Assert.That(holder.ConcurrentCache.ContainsKey(typeof(string))).IsTrue()
                .Because("Entries that do not belong to the unloaded load context must be kept.");
            await Assert.That(holder.PlainCache.ContainsKey(pluginType)).IsTrue()
                .Because("A non-concurrent dictionary is never mutated; the host-caches probe reports it instead.");
            await Assert.That(context.Failures).IsEmpty();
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
        public readonly ConcurrentDictionary<Type, object> ConcurrentCache = new();

        /// <summary>
        /// 普通字典缓存
        /// </summary>
        public readonly Dictionary<Type, object> PlainCache = [];

        /// <inheritdoc />
        public void Dispose()
        {
            ConcurrentCache.Clear();
            PlainCache.Clear();
        }
    }
}
