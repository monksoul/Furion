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
            var beforeEviction = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(5), includeExpressionCaches: true);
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
            var afterEviction = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(5), includeExpressionCaches: true);
            await Assert.That(afterEviction.References.Any(static reference => reference.Field.Contains("_simpleMemberAccessCache", StringComparison.Ordinal))).IsFalse()
                .Because("the static-cache scan must stop attributing the cleared expression cache");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证锚点清理属性链表达式缓存并保持扫描在预算内完成
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClearExpressionCaches_ClearsChainedMemberAccessCache(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("mvc-expression-chain", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            _ = Assembly.Load("Microsoft.AspNetCore.Mvc.ViewFeatures");
            var compilerType = FurionCacheReflection.FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
            await Assert.That(compilerType).IsNotNull();

            SeedChainedMemberAccessCache(compilerType!, pluginType, "Name", "Length", typeof(int));
            cancellationToken.ThrowIfCancellationRequested();

            var beforeEviction = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(2), includeExpressionCaches: true);
            await Assert.That(beforeEviction.Truncated).IsFalse();
            await Assert.That(beforeEviction.References.Any(static reference => reference.Field.Contains("_chainedMemberAccessCache", StringComparison.Ordinal))).IsTrue()
                .Because("the static-cache scan must attribute chained member access caches of plugin model types");

            var outcome = FurionMvcCacheAnchor.ClearExpressionCaches(loadContext, compilerType!, null);

            await Assert.That(outcome.Entries).IsGreaterThan(0)
                .Because("eviction must clear the chained member access entry of the plugin model type");
            var afterEviction = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(2), includeExpressionCaches: true);
            await Assert.That(afterEviction.References.Any(static reference => reference.Field.Contains("_chainedMemberAccessCache", StringComparison.Ordinal))).IsFalse()
                .Because("the static-cache scan must stop attributing the cleared chained cache");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证锚点清理对象结果与对象模型的表达式缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClearExpressionCaches_ClearsObjectResultAndObjectModelCaches(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("mvc-expression-object", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            _ = Assembly.Load("Microsoft.AspNetCore.Mvc.ViewFeatures");
            var compilerType = FurionCacheReflection.FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
            await Assert.That(compilerType).IsNotNull();

            SeedMemberAccessCache(compilerType!, pluginType, "Name", typeof(object));
            SeedMemberAccessCache(
                compilerType!,
                typeof(object),
                typeof(HostModel).GetProperty(nameof(HostModel.Label), BindingFlags.Instance | BindingFlags.Public)!,
                pluginType);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(ReadMemberAccessCount(compilerType!, pluginType, typeof(object))).IsEqualTo(1);
            await Assert.That(ReadMemberAccessCount(compilerType!, typeof(object), pluginType)).IsEqualTo(1);

            var outcome = FurionMvcCacheAnchor.ClearExpressionCaches(loadContext, compilerType!, null);

            await Assert.That(outcome.Entries).IsGreaterThan(0)
                .Because("eviction must clear the object result and object model caches of the plugin type");
            await Assert.That(ReadMemberAccessCount(compilerType!, pluginType, typeof(object))).IsEqualTo(0);
            await Assert.That(ReadMemberAccessCount(compilerType!, typeof(object), pluginType)).IsEqualTo(0);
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
        var property = modelType.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        Fail.Unless(property is not null, "the model property for the cache entry was not found");
        SeedMemberAccessCache(compilerType, modelType, property!, typeof(string));
    }

    /// <summary>
    /// 给指定结果类型的成员访问缓存写入一条成员条目
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="propertyName">属性名</param>
    /// <param name="resultType">结果类型</param>
    private static void SeedMemberAccessCache(Type compilerType, Type modelType, string propertyName, Type resultType)
    {
        var property = modelType.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        Fail.Unless(property is not null, "the model property for the cache entry was not found");
        SeedMemberAccessCache(compilerType, modelType, property!, resultType);
    }

    /// <summary>
    /// 给指定成员与结果类型的成员访问缓存写入一条条目
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="member">缓存键成员</param>
    /// <param name="resultType">结果类型</param>
    private static void SeedMemberAccessCache(Type compilerType, Type modelType, MemberInfo member, Type resultType)
    {
        var closedType = compilerType.MakeGenericType(modelType, resultType);
        var cache = closedType.GetField("_simpleMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);
        Fail.Unless(cache is not null, "the MVC member access cache field was not found");
        var accessorType = typeof(Func<,>).MakeGenericType(modelType, typeof(object));
        var parameter = Expression.Parameter(modelType, "model");
        var accessor = Expression.Lambda(accessorType, Expression.Constant(null, typeof(object)), parameter).Compile();
        var tryAdd = cache!.GetType().GetMethod("TryAdd", [typeof(MemberInfo), accessorType]);
        Fail.Unless(tryAdd is not null, "the MVC member access cache does not expose TryAdd");
        Fail.Unless(tryAdd!.Invoke(cache, [member, accessor]) is true, "the MVC member access cache entry was not added");
    }

    /// <summary>
    /// 给模型类型的属性链缓存写入一条成员条目
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="propertyName">模型属性名</param>
    /// <param name="memberName">属性成员名</param>
    /// <param name="resultType">结果类型</param>
    private static void SeedChainedMemberAccessCache(Type compilerType, Type modelType, string propertyName, string memberName, Type resultType)
    {
        var outerType = compilerType.DeclaringType!;
        var process = outerType.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .First(static method => method.Name == "Process" && method.IsGenericMethodDefinition);
        var property = modelType.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        Fail.Unless(property is not null, "the model property for the chained cache entry was not found");
        var member = property!.PropertyType.GetProperty(memberName, BindingFlags.Instance | BindingFlags.Public);
        Fail.Unless(member is not null, "the chained member for the cache entry was not found");
        var parameter = Expression.Parameter(modelType, "model");
        var body = Expression.Property(Expression.Property(parameter, property!), member!);
        var lambdaType = typeof(Func<,>).MakeGenericType(modelType, resultType);
        var lambda = Expression.Lambda(lambdaType, body, parameter);
        _ = process.MakeGenericMethod(modelType, resultType).Invoke(null, [lambda]);
        var closedType = compilerType.MakeGenericType(modelType, resultType);
        var cache = closedType.GetField("_chainedMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        var count = cache?.GetType().GetProperty("Count")?.GetValue(cache);
        Fail.Unless(count is > 0, "the chained member access cache entry was not added");
    }

    /// <summary>
    /// 读取模型类型的简单成员访问缓存条目数
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <returns>缓存条目数，字段取不到时返回 -1</returns>
    private static int ReadMemberAccessCount(Type compilerType, Type modelType) =>
        ReadMemberAccessCount(compilerType, modelType, typeof(string));

    /// <summary>
    /// 读取指定结果类型的简单成员访问缓存条目数
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="resultType">结果类型</param>
    /// <returns>缓存条目数，字段取不到时返回 -1</returns>
    private static int ReadMemberAccessCount(Type compilerType, Type modelType, Type resultType)
    {
        var closedType = compilerType.MakeGenericType(modelType, resultType);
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
