// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件缓存反射工具测试
/// </summary>
public sealed class FurionCacheReflectionTests
{
    /// <summary>
    /// 并发字典按泛型清空，不能因缺少非泛型字典接口而漏清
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
    /// 并发字典按类型归属精准剔除，不整体清空其他插件的条目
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
    /// 装载上下文不匹配时按程序集身份仍能识别归属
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
    /// 装载上下文不匹配时按程序集身份移除条目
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

        var contextOnly = FurionCacheReflection.RemoveTypeKeyedEntriesOwnedBy((IDictionary)cache, cache.GetType(), foreignContext);
        await Assert.That(contextOnly).IsEqualTo(0);

        var removed = FurionCacheReflection.RemoveTypeKeyedEntriesOwnedBy((IDictionary)cache, cache.GetType(), foreignContext, typeof(FurionCacheReflectionTests).Assembly);

        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(cache).HasSingleItem();
        await Assert.That(cache.ContainsKey(typeof(string))).IsTrue();
    }

    /// <summary>
    /// 并发字典按程序集身份移除条目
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
    /// 不同装载上下文不误删默认上下文的类型条目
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
    /// 非字典对象不误判为可清空
    /// </summary>
    [Test]
    public async Task TryClearDictionary_NonDictionary_ReturnsFalse()
    {
        await Assert.That(FurionCacheReflection.TryClearDictionary(new object())).IsFalse();
        await Assert.That(FurionCacheReflection.TryClearDictionary(null)).IsFalse();
    }
}
