// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Views;
using System.Linq.Expressions;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// MVC 逐模型表达式缓存的测试
/// </summary>
/// <remarks>
/// 锚点只清插件模型类型的封闭缓存。
/// 宿主模型类型的缓存保持不变。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionMvcExpressionCacheTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化逐模型表达式缓存测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionMvcExpressionCacheTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证锚点清空插件模型类型的成员访问缓存并保留宿主模型类型的缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClearExpressionCaches_EmptiesPluginModelCache_AndKeepsHostModelCache(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("mvc-expression-cache", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            _ = Assembly.Load("Microsoft.AspNetCore.Mvc.ViewFeatures");
            var compilerType = FurionCacheReflection.FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
            await Assert.That(compilerType).IsNotNull();

            SeedMemberAccessCache(compilerType!, pluginType, "Name");
            SeedMemberAccessCache(compilerType!, typeof(HostModel), nameof(HostModel.Label));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(ReadMemberAccessCount(compilerType!, pluginType)).IsEqualTo(1)
                .Because("the plugin model type must have one member access entry before eviction");
            await Assert.That(ReadMemberAccessCount(compilerType!, typeof(HostModel))).IsEqualTo(1)
                .Because("the host model type must have one member access entry before eviction");
            var beforeEviction = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(5));
            await Assert.That(beforeEviction.References.Any(static reference => reference.Field.Contains("_simpleMemberAccessCache", StringComparison.Ordinal))).IsTrue()
                .Because("the static-cache scan must attribute the closed expression cache of the plugin model type");

            var outcome = FurionMvcCacheAnchor.ClearExpressionCaches(loadContext, compilerType!, null);

            await Assert.That(outcome.ClosedTypes).IsGreaterThan(0);
            await Assert.That(outcome.Entries).IsGreaterThan(0)
                .Because("the eviction must report the plugin model entry it removed");
            await Assert.That(ReadMemberAccessCount(compilerType!, pluginType)).IsEqualTo(0)
                .Because("the member access cache of the unloaded plugin model type must be cleared");
            await Assert.That(ReadMemberAccessCount(compilerType!, typeof(HostModel))).IsEqualTo(1)
                .Because("the member access cache of a host model type must be kept");
            var afterEviction = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(5));
            await Assert.That(afterEviction.References.Any(static reference => reference.Field.Contains("_simpleMemberAccessCache", StringComparison.Ordinal))).IsFalse()
                .Because("the static-cache scan must stop attributing the cleared expression cache");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 给模型类型的成员访问缓存写入一条成员条目
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="propertyName">属性名</param>
    private static void SeedMemberAccessCache(Type compilerType, Type modelType, string propertyName)
    {
        var closedType = compilerType.MakeGenericType(modelType, typeof(string));
        var cache = closedType.GetField("_simpleMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);
        Fail.Unless(cache is not null, "the MVC member access cache field was not found");
        var property = modelType.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        Fail.Unless(property is not null, "the model property for the cache entry was not found");
        var accessorType = typeof(Func<,>).MakeGenericType(modelType, typeof(object));
        var parameter = Expression.Parameter(modelType, "model");
        var accessor = Expression.Lambda(accessorType, Expression.Constant(null, typeof(object)), parameter).Compile();
        var tryAdd = cache!.GetType().GetMethod("TryAdd", [typeof(MemberInfo), accessorType]);
        Fail.Unless(tryAdd is not null, "the MVC member access cache does not expose TryAdd");
        Fail.Unless(tryAdd!.Invoke(cache, [property, accessor]) is true, "the MVC member access cache entry was not added");
    }

    /// <summary>
    /// 读取模型类型的简单成员访问缓存条目数
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <returns>缓存条目数，字段取不到时返回 -1</returns>
    private static int ReadMemberAccessCount(Type compilerType, Type modelType)
    {
        var closedType = compilerType.MakeGenericType(modelType, typeof(string));
        var cache = closedType.GetField("_simpleMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        return cache?.GetType().GetProperty("Count")?.GetValue(cache) is int count ? count : -1;
    }

    /// <summary>
    /// 测试用宿主模型类型
    /// </summary>
    public sealed class HostModel
    {
        /// <summary>
        /// 标签
        /// </summary>
        public string Label { get; set; } = string.Empty;
    }
}
