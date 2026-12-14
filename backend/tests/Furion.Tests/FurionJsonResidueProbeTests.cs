// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Furion.Tests;

/// <summary>
/// JSON 残留探针的测试
/// </summary>
/// <remarks>
/// 探针只报告归属被卸载插件的 JSON 类型元数据。
/// 锚点清理之后必须报告干净。
/// </remarks>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionJsonResidueProbeTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化 JSON 残留探针测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionJsonResidueProbeTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证探针报告跟踪选项里的插件类型元数据
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_TrackedOptionsOfPluginType_ReportsLeak(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("json-residue-probe", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var options = SeedTrackedOptions(pluginType);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = new FurionJsonResidueProbe().Inspect("json-residue-probe",
                new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.Json);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains("Plugin.PluginDto");
            await Assert.That(options.IsReadOnly).IsTrue();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证锚点清理后探针报告干净
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_AfterAnchorEvict_ReportsClean(CancellationToken cancellationToken)
    {
        var loadContext = new AssemblyLoadContext("json-residue-probe-clean", isCollectible: true);
        try
        {
            var pluginAssembly = loadContext.LoadFromAssemblyPath(_fixture.AssemblyPath);
            var pluginType = pluginAssembly.GetType("Plugin.PluginDto", throwOnError: true)!;
            var options = SeedTrackedOptions(pluginType);
            using var services = new ServiceCollection().BuildServiceProvider();
            var context = new FurionCacheEvictionContext("json-residue-probe-clean", pluginAssembly, loadContext, services);

            new FurionJsonCacheAnchor().Evict(context);
            cancellationToken.ThrowIfCancellationRequested();

            var leak = new FurionJsonResidueProbe().Inspect("json-residue-probe-clean",
                new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(context.Failures).IsEmpty();
            await Assert.That(leak).IsNull();
            await Assert.That(options.GetTypeInfo(pluginType)).IsNotNull();
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证宿主注册了 JSON 残留探针
    /// </summary>
    [Test]
    public async Task Host_RegistersJsonProbe()
    {
        using var app = TestHelpers.CreateApp();
        var sources = app.App.Services.GetServices<IFurionPluginResidueProbe>()
            .Select(static probe => probe.Source)
            .ToArray();

        await Assert.That(sources).Contains(FurionPluginResidueSources.Json);
    }

    /// <summary>
    /// 让运行时跟踪选项缓存插件类型元数据
    /// </summary>
    /// <param name="pluginType">插件类型</param>
    /// <returns>被运行时跟踪的选项实例</returns>
    private static JsonSerializerOptions SeedTrackedOptions(Type pluginType)
    {
        var options = new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        options.MakeReadOnly();
        _ = options.GetTypeInfo(pluginType);
        return options;
    }
}
