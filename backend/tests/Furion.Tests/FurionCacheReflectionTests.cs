// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件缓存反射工具测试
/// </summary>
public sealed class FurionCacheReflectionTests
{
    /// <summary>
    /// 验证并发字典被清空
    /// </summary>
    [Test]
    public async Task TryClearDictionary_ConcurrentDictionary_ClearsEntries()
    {
        var cache = new ConcurrentDictionary<string, int>();
        cache["one"] = 1;
        cache["two"] = 2;

        await Assert.That(FurionCacheReflection.TryClearDictionary(cache)).IsTrue();
        await Assert.That(cache).IsEmpty();
    }

    /// <summary>
    /// 验证按类型归属移除默认装载上下文的条目
    /// </summary>
    [Test]
    public async Task RemoveTypeKeyedConcurrentEntries_RemovesOnlyOwnedTypes()
    {
        var cache = new ConcurrentDictionary<Type, object>();
        cache[typeof(FurionCacheReflectionTests)] = new object();
        cache[typeof(string)] = new object();

        var removed = FurionCacheReflection.RemoveTypeKeyedConcurrentEntries(cache, AssemblyLoadContext.Default);

        await Assert.That(removed).IsEqualTo(2);
        await Assert.That(cache).IsEmpty();
    }

    /// <summary>
    /// 验证上下文不匹配时按程序集身份判定归属
    /// </summary>
    /// <remarks>
    /// 泛型参数与数组按程序集身份判定。
    /// </remarks>
    [Test]
    public async Task OwnedByAssembly_MatchesAssemblyAndGenericArguments()
    {
        var assembly = typeof(FurionCacheReflectionTests).Assembly;

        await Assert.That(FurionCacheReflection.OwnedByAssembly(typeof(FurionCacheReflectionTests), assembly)).IsTrue();
        await Assert.That(FurionCacheReflection.OwnedByAssembly(typeof(List<FurionCacheReflectionTests>), assembly)).IsTrue();
        await Assert.That(FurionCacheReflection.OwnedByAssembly(typeof(FurionCacheReflectionTests[]), assembly)).IsTrue();
        await Assert.That(FurionCacheReflection.OwnedByAssembly(typeof(string), assembly)).IsFalse();
    }

    /// <summary>
    /// 验证上下文不匹配时按程序集身份移除条目
    /// </summary>
    /// <remarks>
    /// 上下文不匹配时按上下文判定返回零，按程序集身份判定移除一条。
    /// </remarks>
    [Test]
    public async Task RemoveTypeKeyedEntriesOwnedBy_MatchesByAssemblyWhenContextDiffers()
    {
        var foreignContext = new AssemblyLoadContext("cache-reflection-foreign", isCollectible: true);
        var cache = new ConcurrentDictionary<Type, object>();
        cache[typeof(FurionCacheReflectionTests)] = new object();
        cache[typeof(string)] = new object();

        var contextOnly = FurionCacheReflection.RemoveTypeKeyedEntriesOwnedBy((IDictionary)cache, foreignContext);
        await Assert.That(contextOnly).IsEqualTo(0);

        var removed = FurionCacheReflection.RemoveTypeKeyedEntriesOwnedBy((IDictionary)cache, foreignContext, typeof(FurionCacheReflectionTests).Assembly);

        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(cache).HasSingleItem();
        await Assert.That(cache.ContainsKey(typeof(string))).IsTrue();
    }

    /// <summary>
    /// 验证带上下文的清空只处理并发字典
    /// </summary>
    /// <remarks>
    /// 普通字典在带上下文清理时保持原样。
    /// </remarks>
    [Test]
    public async Task ClearConcurrentDictionaries_WithContext_KeepsPlainDictionary()
    {
        var host = new MixedDictionaryHost();
        var fieldCache = new ConditionalWeakTable<Type, FieldInfo[]>();
        fieldCache.Add(typeof(MixedDictionaryHost), typeof(MixedDictionaryHost).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));

        var cleared = FurionCacheReflection.ClearConcurrentDictionaries(host, fieldCache, AssemblyLoadContext.Default);

        await Assert.That(cleared).IsEqualTo(1);
        await Assert.That(host.Concurrent).IsEmpty();
        await Assert.That(host.Plain).HasSingleItem();
        await Assert.That(host.Plain["kept"]).IsEqualTo(1);
    }

    /// <summary>
    /// 同时持有并发字典与普通字典的清理宿主
    /// </summary>
    private sealed class MixedDictionaryHost
    {
        /// <summary>
        /// 并发字典存储
        /// </summary>
        private readonly ConcurrentDictionary<string, int> _concurrent = new();

        /// <summary>
        /// 普通字典存储
        /// </summary>
        private readonly Dictionary<string, int> _plain = new() { ["kept"] = 1 };

        /// <summary>
        /// 初始化清理宿主
        /// </summary>
        public MixedDictionaryHost() => _concurrent["gone"] = 2;

        /// <summary>
        /// 并发字典视图
        /// </summary>
        public ConcurrentDictionary<string, int> Concurrent => _concurrent;

        /// <summary>
        /// 普通字典视图
        /// </summary>
        public Dictionary<string, int> Plain => _plain;
    }

    /// <summary>
    /// 验证并发字典按程序集身份移除条目
    /// </summary>
    [Test]
    public async Task RemoveTypeKeyedConcurrentEntries_MatchesByAssemblyWhenContextDiffers()
    {
        var foreignContext = new AssemblyLoadContext("cache-reflection-concurrent", isCollectible: true);
        var cache = new ConcurrentDictionary<Type, object>();
        cache[typeof(FurionCacheReflectionTests)] = new object();
        cache[typeof(string)] = new object();

        var removed = FurionCacheReflection.RemoveTypeKeyedConcurrentEntries(cache, foreignContext, typeof(FurionCacheReflectionTests).Assembly);

        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(cache).HasSingleItem();
    }

    /// <summary>
    /// 验证外来上下文不误删宿主类型条目
    /// </summary>
    [Test]
    public async Task RemoveTypeKeyedConcurrentEntries_KeepsForeignTypes()
    {
        var context = new AssemblyLoadContext("cache-reflection-test", isCollectible: true);
        var cache = new ConcurrentDictionary<Type, object>();
        cache[typeof(FurionCacheReflectionTests)] = new object();

        var removed = FurionCacheReflection.RemoveTypeKeyedConcurrentEntries(cache, context);

        await Assert.That(removed).IsEqualTo(0);
        await Assert.That(cache).HasSingleItem();
    }

    /// <summary>
    /// 验证非字典对象不判为可清空
    /// </summary>
    [Test]
    public async Task TryClearDictionary_NonDictionary_ReturnsFalse()
    {
        await Assert.That(FurionCacheReflection.TryClearDictionary(new object())).IsFalse();
        await Assert.That(FurionCacheReflection.TryClearDictionary(null)).IsFalse();
    }
}
