// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 接口描述缓存残留探针测试
/// </summary>
public sealed class FurionApiDescriptionResidueProbeTests
{
    /// <summary>
    /// 验证缓存字段取不到时返回未知而不是干净
    /// </summary>
    [Test]
    public async Task InspectOutcome_UnresolvedCacheField_ReportsIncomplete()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IApiDescriptionGroupCollectionProvider, ShapeMismatchProvider>()
            .BuildServiceProvider();
        var context = new AssemblyLoadContext("api-description-shape-probe", isCollectible: true);
        try
        {
            var probe = new FurionApiDescriptionResidueProbe(services);
            var weak = new WeakReference<AssemblyLoadContext>(context);

            var outcome = probe.InspectOutcome("plugin.api-description", weak);
            var leak = probe.Inspect("plugin.api-description", weak);

            await Assert.That(outcome.Status).IsEqualTo(FurionPluginResidueProbeStatus.Unknown);
            await Assert.That(outcome.Detail).Contains("ApiDescriptionGroupCollectionProvider");
            await Assert.That(leak).IsNull();
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 验证没有接口描述服务时返回干净
    /// </summary>
    [Test]
    public async Task InspectOutcome_NoProvider_ReportsClean()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var context = new AssemblyLoadContext("api-description-no-provider", isCollectible: true);
        try
        {
            var probe = new FurionApiDescriptionResidueProbe(services);

            var outcome = probe.InspectOutcome("plugin.api-description", new WeakReference<AssemblyLoadContext>(context));

            await Assert.That(outcome.Status).IsEqualTo(FurionPluginResidueProbeStatus.Clean);
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// 返回类型名不匹配的接口描述提供者
    /// </summary>
    private sealed class ShapeMismatchProvider : IApiDescriptionGroupCollectionProvider
    {
        /// <summary>
        /// 空接口描述集合
        /// </summary>
        public ApiDescriptionGroupCollection ApiDescriptionGroups => new([], 0);
    }
}
