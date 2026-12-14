// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Runtime;
using System.Collections;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Furion.Tests;

/// <summary>
/// JSON 跟踪选项缓存的测试
/// </summary>
/// <remarks>
/// 运行时跟踪表里的选项实例同样在清理范围内。
/// 只移除插件类型条目，宿主类型条目保留。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionJsonTrackedOptionsCacheTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化 JSON 跟踪选项缓存测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionJsonTrackedOptionsCacheTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证锚点清空跟踪选项里的插件类型条目并保留宿主类型条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Evict_ClearsTrackedOptionsOfPluginType_AndKeepsHostType(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("json-tracked-options", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
            options.MakeReadOnly();
            _ = options.GetTypeInfo(pluginType);
            _ = options.GetTypeInfo(typeof(HostContract));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(ReadCachedTypes(options)).Contains(pluginType)
                .Because("the tracked options instance must hold the plugin type metadata before eviction");
            await Assert.That(ReadCachedTypes(options)).Contains(typeof(HostContract))
                .Because("the tracked options instance must hold the host type metadata before eviction");
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("json-tracked-options", pluginAssembly, loadContext, services);

            new FurionJsonCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(context.MissingTargets).IsEmpty();
            await Assert.That(ReadCachedTypes(options)).DoesNotContain(pluginType)
                .Because("the plugin type metadata cache entry must be removed from the tracked options instance");
            await Assert.That(ReadCachedTypes(options)).Contains(typeof(HostContract))
                .Because("the host type metadata cache entry must be kept");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 读取选项实例缓存里的类型键
    /// </summary>
    /// <param name="options">JSON 序列化选项</param>
    /// <returns>缓存的类型键</returns>
    private static List<object> ReadCachedTypes(JsonSerializerOptions options)
    {
        var types = new List<object>();
        var cachingContext = typeof(JsonSerializerOptions)
            .GetField("_cachingContext", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(options);
        var cache = cachingContext?.GetType()
            .GetField("_cache", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(cachingContext);
        if (cache?.GetType().GetProperty("Keys", BindingFlags.Instance | BindingFlags.Public)?.GetValue(cache) is not IEnumerable keys)
        {
            return types;
        }

        types.AddRange(keys.Cast<object>());
        return types;
    }

    /// <summary>
    /// 测试用宿主契约类型
    /// </summary>
    public sealed class HostContract
    {
        /// <summary>
        /// 标识
        /// </summary>
        public int Id { get; set; }
    }
}
