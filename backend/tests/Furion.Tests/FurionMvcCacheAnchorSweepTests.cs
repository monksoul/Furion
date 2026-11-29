// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Runtime;
using System.Collections.Concurrent;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 静态类型缓存清扫行为的测试
/// </summary>
/// <remarks>
/// 以测试程序集自有的静态字典作为观测点。
/// 并发字典里引用被卸载上下文的条目会被清掉，无关条目保持不动。
/// 普通字典没有并发写保证，清扫只登记失败，不改写内容。
/// </remarks>
public sealed class FurionMvcCacheAnchorSweepTests
{
    /// <summary>
    /// 被扫描的并发字典，键为类型
    /// </summary>
    private static readonly ConcurrentDictionary<Type, object> s_entries = new();

    /// <summary>
    /// 被扫描的普通字典，键为类型
    /// </summary>
    private static readonly Dictionary<Type, object> s_plainEntries = [];

    /// <summary>
    /// 并发字典里引用被卸载上下文的条目会被清掉
    /// </summary>
    [Test]
    public async Task EvictStaticTypeCaches_RemovesEntriesReferencingTheContext()
    {
        var loadContext = new AssemblyLoadContext("sweep-target", isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(typeof(FurionMvcCacheAnchorSweepTests).Assembly.Location);
            var pluginType = assembly.GetTypes().First(type => type.FullName?.Contains(nameof(FurionMvcCacheAnchorSweepTests), StringComparison.Ordinal) == true);
            s_entries[pluginType] = new object();
            s_entries[typeof(string)] = new object();

            FurionMvcCacheAnchor.EvictStaticTypeCaches(CreateContext(loadContext, assembly), NullLogger.Instance);

            await Assert.That(s_entries.ContainsKey(pluginType)).IsFalse();
            await Assert.That(s_entries.ContainsKey(typeof(string))).IsTrue();
        }
        finally
        {
            s_entries.Clear();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 普通字典没有并发写保证，清扫只登记失败不改写
    /// </summary>
    [Test]
    public async Task EvictStaticTypeCaches_PlainDictionary_IsNotMutatedAndReported()
    {
        var loadContext = new AssemblyLoadContext("sweep-plain-target", isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(typeof(FurionMvcCacheAnchorSweepTests).Assembly.Location);
            var pluginType = assembly.GetTypes().First(type => type.FullName?.Contains(nameof(FurionMvcCacheAnchorSweepTests), StringComparison.Ordinal) == true);
            s_plainEntries[pluginType] = new object();

            var context = CreateContext(loadContext, assembly);
            FurionMvcCacheAnchor.EvictStaticTypeCaches(context, NullLogger.Instance);

            await Assert.That(s_plainEntries.ContainsKey(pluginType)).IsTrue();
            await Assert.That(context.Failures.Count).IsGreaterThan(0);
        }
        finally
        {
            s_plainEntries.Clear();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 普通字典只登记失败当且仅当它确实引用被卸载的上下文
    /// </summary>
    /// <remarks>
    /// BCL 与框架里的普通缓存与插件无关，不应在每次卸载时被报成残留。
    /// 普通字典里只放与插件无关的条目。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task EvictStaticTypeCaches_PlainDictionaryWithoutReferences_IsNotReported(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("sweep-unrelated-target", isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(typeof(FurionMvcCacheAnchorSweepTests).Assembly.Location);

            s_plainEntries[typeof(string)] = new object();

            var context = CreateContext(loadContext, assembly);
            FurionMvcCacheAnchor.EvictStaticTypeCaches(context, NullLogger.Instance);

            await Assert.That(s_plainEntries.ContainsKey(typeof(string))).IsTrue();
            await Assert.That(context.Failures.Any(static reason => reason.Contains(nameof(s_plainEntries), StringComparison.Ordinal))).IsFalse();
        }
        finally
        {
            s_plainEntries.Clear();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 构造缓存剔除上下文
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <returns>缓存剔除上下文</returns>
    private static FurionCacheEvictionContext CreateContext(AssemblyLoadContext loadContext, Assembly assembly)
        => new("sweep-target", assembly, loadContext, new ServiceCollection().BuildServiceProvider());
}
