// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 不可回收程序集副本探针的测试
/// </summary>
/// <remarks>
/// 插件文件被 <c>Assembly.LoadFile</c> 再装载一份时，那份副本住在不可回收上下文里。
/// 探针直接指认这份副本，插件作者按报告改装载方式。
/// </remarks>
public sealed class FurionNonCollectibleLoadResidueProbeTests
{
    /// <summary>
    /// 验证插件文件被 LoadFile 再装载一份时探针报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_LoadFileCopyOfPluginFile_ReportsLeak(CancellationToken cancellationToken)
    {
        using var fixture = new PluginDtoFixture();
        var loadContext = new AssemblyLoadContext("non-collectible-load", isCollectible: true);
        try
        {
            loadContext.LoadFromAssemblyPath(fixture.AssemblyPath);
            _ = Assembly.LoadFile(fixture.AssemblyPath);

            var probe = new FurionNonCollectibleLoadResidueProbe();
            var leak = probe.Inspect("plugin.non-collectible-load", new WeakReference<AssemblyLoadContext>(loadContext));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.NonCollectibleLoads);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains("PluginDto");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证插件文件只装载进可回收上下文时探针不报告残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_CollectibleContextOnly_ReportsNoLeak(CancellationToken cancellationToken)
    {
        using var fixture = new PluginDtoFixture();
        var loadContext = new AssemblyLoadContext("non-collectible-clean", isCollectible: true);
        try
        {
            loadContext.LoadFromAssemblyPath(fixture.AssemblyPath);

            var probe = new FurionNonCollectibleLoadResidueProbe();
            var leak = probe.Inspect("plugin.non-collectible-clean", new WeakReference<AssemblyLoadContext>(loadContext));
            cancellationToken.ThrowIfCancellationRequested();

            await Assert.That(leak).IsNull()
                .Because("Nothing was loaded outside the collectible load context, so there is no permanent copy to report.");
        }
        finally
        {
            loadContext.Unload();
        }
    }
}
