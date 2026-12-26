// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Views;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Linq.Expressions;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 表达式缓存候选完整性的测试
/// </summary>
/// <remarks>
/// 属性链在层数上限内必须清干净。
/// 超出上限时候选必须标记不完整，不允许当作扫完。
/// </remarks>
[ClassDataSource<PluginChainFixture>(Shared = SharedType.PerClass)]
public sealed class FurionMvcExpressionChainDepthTests
{
    /// <summary>
    /// 属性链插件程序集夹具
    /// </summary>
    private readonly PluginChainFixture _fixture;

    /// <summary>
    /// 初始化候选完整性测试
    /// </summary>
    /// <param name="fixture">属性链插件程序集夹具</param>
    public FurionMvcExpressionChainDepthTests(PluginChainFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证五层属性链清干净且候选完整
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClearExpressionCaches_FiveLevelChain_ClearsAndStaysComplete(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("expression-chain-five", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.ShallowAssemblyPath);
            var modelType = pluginAssembly.GetType("PluginShallow.Shallow1", throwOnError: true)!;
            var compilerType = ResolveCompilerType();
            SeedChainedCache(compilerType, modelType, ["Next", "Next", "Next", "Next", "Leaf"], typeof(int));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(ReadChainedCount(compilerType, modelType, typeof(int))).IsGreaterThan(0)
                .Because("the five level chain must seed a chained member access entry before eviction");

            var outcome = FurionMvcCacheAnchor.ClearExpressionCaches(loadContext, compilerType, null);

            await Assert.That(outcome.IncompleteReason).IsNull()
                .Because("a five level chain must stay inside the candidate depth limit");
            await Assert.That(ReadChainedCount(compilerType, modelType, typeof(int))).IsEqualTo(0)
                .Because("the chained member access entry of the five level chain must be cleared");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证六层属性链标记候选不完整
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClearExpressionCaches_SixLevelChain_MarksCandidatesIncomplete(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("expression-chain-six", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.ChainAssemblyPath);
            var modelType = pluginAssembly.GetType("PluginChain.Chain1", throwOnError: true)!;
            var leafType = pluginAssembly.GetType("PluginChain.Chain7", throwOnError: true)!;
            var compilerType = ResolveCompilerType();
            SeedChainedCache(compilerType, modelType, ["Next", "Next", "Next", "Next", "Next", "Next"], leafType);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(ReadChainedCount(compilerType, modelType, leafType)).IsGreaterThan(0)
                .Because("the six level chain must seed a chained member access entry before eviction");

            var outcome = FurionMvcCacheAnchor.ClearExpressionCaches(loadContext, compilerType, null);

            await Assert.That(outcome.IncompleteReason).IsNotNull()
                .Because("a six level chain leaves closed caches outside the candidate set, so the candidates are not complete");
            await Assert.That(outcome.IncompleteReason!).Contains("stopped at 5 level(s)")
                .Because("the incomplete reason must name the depth limit that stopped the expansion");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证候选不完整时静态缓存扫描不当作扫完
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FindContextReferences_SixLevelChain_ReportsIncompleteReason(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("expression-chain-probe", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.ChainAssemblyPath);
            _ = pluginAssembly.GetType("PluginChain.Chain1", throwOnError: true)!;
            cancellationToken.ThrowIfCancellationRequested();

            var scan = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(5),
                includeExpressionCaches: true);

            await Assert.That(scan.IncompleteReason).IsNotNull()
                .Because("the static cache scan must not report a complete candidate set when the chain exceeded the depth limit");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证引用插件的集合类型作为视图模型时候选覆盖到
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClearExpressionCaches_CollectionViewModel_ClearsClosedCollectionCache(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("expression-collection", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.CollectionAssemblyPath);
            var itemType = pluginAssembly.GetType("PluginCollection.PluginItem", throwOnError: true)!;
            var collectionType = typeof(List<>).MakeGenericType(itemType);
            var compilerType = ResolveCompilerType();
            var member = collectionType.GetProperty("Count", BindingFlags.Instance | BindingFlags.Public)!;
            SeedSimpleCache(compilerType, collectionType, member, typeof(object));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(ReadSimpleCount(compilerType, collectionType, typeof(object))).IsGreaterThan(0)
                .Because("the collection view model must seed a member access entry before eviction");

            var outcome = FurionMvcCacheAnchor.ClearExpressionCaches(loadContext, compilerType, null);

            await Assert.That(outcome.IncompleteReason).IsNull();
            await Assert.That(ReadSimpleCount(compilerType, collectionType, typeof(object))).IsEqualTo(0)
                .Because("a plugin-referencing collection type used as the view model must be inside the candidate set");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 解析表达式编译器封闭泛型
    /// </summary>
    /// <returns>表达式编译器封闭泛型</returns>
    private static Type ResolveCompilerType()
    {
        _ = Assembly.Load("Microsoft.AspNetCore.Mvc.ViewFeatures");
        var compilerType = FurionCacheReflection.FindTypeByName(FurionCacheAnchorTargets.CachedExpressionCompiler);
        Fail.Unless(compilerType is not null, "the MVC cached expression compiler type was not found");
        return compilerType!;
    }

    /// <summary>
    /// 给属性链表达式缓存写入一条成员条目
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="propertyPath">属性名路径</param>
    /// <param name="resultType">结果类型</param>
    private static void SeedChainedCache(Type compilerType, Type modelType, string[] propertyPath, Type resultType)
    {
        var outerType = compilerType.DeclaringType!;
        var process = outerType.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .First(static method => method.Name == "Process" && method.IsGenericMethodDefinition);
        var parameter = Expression.Parameter(modelType, "model");
        Expression body = parameter;
        var current = modelType;
        foreach (var name in propertyPath)
        {
            var property = current.GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            Fail.Unless(property is not null, $"the chain property '{name}' was not found on {current.FullName}");
            body = Expression.Property(body, property!);
            current = property!.PropertyType;
        }

        var lambdaType = typeof(Func<,>).MakeGenericType(modelType, resultType);
        var lambda = Expression.Lambda(lambdaType, body, parameter);
        _ = process.MakeGenericMethod(modelType, resultType).Invoke(null, [lambda]);
    }

    /// <summary>
    /// 给成员访问缓存写入一条条目
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="member">缓存键成员</param>
    /// <param name="resultType">结果类型</param>
    private static void SeedSimpleCache(Type compilerType, Type modelType, MemberInfo member, Type resultType)
    {
        var closedType = compilerType.MakeGenericType(modelType, resultType);
        var cache = closedType.GetField("_simpleMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        Fail.Unless(cache is not null, "the MVC member access cache field was not found");
        var accessorType = typeof(Func<,>).MakeGenericType(modelType, typeof(object));
        var parameter = Expression.Parameter(modelType, "model");
        var accessor = Expression.Lambda(accessorType, Expression.Constant(null, typeof(object)), parameter).Compile();
        var tryAdd = cache!.GetType().GetMethod("TryAdd", [typeof(MemberInfo), accessorType]);
        Fail.Unless(tryAdd is not null, "the MVC member access cache does not expose TryAdd");
        Fail.Unless(tryAdd!.Invoke(cache, [member, accessor]) is true, "the MVC member access cache entry was not added");
    }

    /// <summary>
    /// 读取成员访问缓存条目数
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="resultType">结果类型</param>
    /// <returns>缓存条目数，字段取不到时返回 -1</returns>
    private static int ReadSimpleCount(Type compilerType, Type modelType, Type resultType)
    {
        var closedType = compilerType.MakeGenericType(modelType, resultType);
        var cache = closedType.GetField("_simpleMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        return cache?.GetType().GetProperty("Count")?.GetValue(cache) is int count ? count : -1;
    }

    /// <summary>
    /// 读取属性链表达式缓存条目数
    /// </summary>
    /// <param name="compilerType">表达式编译器封闭泛型</param>
    /// <param name="modelType">模型类型</param>
    /// <param name="resultType">结果类型</param>
    /// <returns>缓存条目数，字段取不到时返回 -1</returns>
    private static int ReadChainedCount(Type compilerType, Type modelType, Type resultType)
    {
        var closedType = compilerType.MakeGenericType(modelType, resultType);
        var cache = closedType.GetField("_chainedMemberAccessCache", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        return cache?.GetType().GetProperty("Count")?.GetValue(cache) is int count ? count : -1;
    }
}

/// <summary>
/// 属性链插件程序集夹具，全类编译一次
/// </summary>
/// <remarks>
/// 浅链与深链各编译一个程序集，互不干扰候选完整性判定。
/// 夹具随测试类创建一次，<c>Dispose</c> 时删除编译输出的临时目录。
/// </remarks>
public sealed class PluginChainFixture : IDisposable
{
    /// <summary>
    /// 临时目录
    /// </summary>
    private readonly string _directory;

    /// <summary>
    /// 创建夹具并编译两个属性链插件程序集
    /// </summary>
    public PluginChainFixture()
    {
        _directory = TestHelpers.CreateTempDirectory();
        ShallowAssemblyPath = Path.Combine(_directory, "PluginShallow.dll");
        ChainAssemblyPath = Path.Combine(_directory, "PluginChain.dll");
        CollectionAssemblyPath = Path.Combine(_directory, "PluginCollection.dll");
        CompilePluginAssembly(ShallowAssemblyPath, "PluginShallow", """
            namespace PluginShallow
            {
                public sealed class Shallow1 { public Shallow2 Next { get; set; } = new Shallow2(); }
                public sealed class Shallow2 { public Shallow3 Next { get; set; } = new Shallow3(); }
                public sealed class Shallow3 { public Shallow4 Next { get; set; } = new Shallow4(); }
                public sealed class Shallow4 { public Shallow5 Next { get; set; } = new Shallow5(); }
                public sealed class Shallow5 { public int Leaf { get; set; } }
            }
            """);
        CompilePluginAssembly(ChainAssemblyPath, "PluginChain", """
            namespace PluginChain
            {
                public sealed class Chain1 { public Chain2 Next { get; set; } = new Chain2(); }
                public sealed class Chain2 { public Chain3 Next { get; set; } = new Chain3(); }
                public sealed class Chain3 { public Chain4 Next { get; set; } = new Chain4(); }
                public sealed class Chain4 { public Chain5 Next { get; set; } = new Chain5(); }
                public sealed class Chain5 { public Chain6 Next { get; set; } = new Chain6(); }
                public sealed class Chain6 { public Chain7 Next { get; set; } = new Chain7(); }
                public sealed class Chain7 { public int Leaf { get; set; } }
            }
            """);
        CompilePluginAssembly(CollectionAssemblyPath, "PluginCollection", """
            namespace PluginCollection
            {
                public sealed class PluginItem { public int Value { get; set; } }
                public sealed class PluginHolder { public System.Collections.Generic.List<PluginItem> Items { get; set; } = new System.Collections.Generic.List<PluginItem>(); }
            }
            """);
    }

    /// <summary>
    /// 五层属性链插件程序集路径
    /// </summary>
    public string ShallowAssemblyPath { get; }

    /// <summary>
    /// 六层属性链插件程序集路径
    /// </summary>
    public string ChainAssemblyPath { get; }

    /// <summary>
    /// 集合视图模型插件程序集路径
    /// </summary>
    public string CollectionAssemblyPath { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        TestHelpers.TryDeleteDirectory(_directory);
    }

    /// <summary>
    /// 编译只含属性链类型的插件程序集
    /// </summary>
    /// <param name="path">输出程序集路径</param>
    /// <param name="assemblyName">程序集名</param>
    /// <param name="source">插件源码</param>
    private static void CompilePluginAssembly(string path, string assemblyName, string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));
        var references = FurionTestPluginCompiler.BuildReferences().Values.ToList();
        var compilation = CSharpCompilation.Create(
            assemblyName,
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Fail.Unless(result.Success, $"the {assemblyName} test assembly did not compile");
        File.WriteAllBytes(path, stream.ToArray());
    }
}
