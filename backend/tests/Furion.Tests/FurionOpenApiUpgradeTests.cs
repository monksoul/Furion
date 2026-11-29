// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// OpenAPI 插件同版本重装升级的回归
/// </summary>
/// <remarks>
/// 同版本重装升级走缓存释放与旧装载上下文回收路径。
/// </remarks>
public sealed class FurionOpenApiUpgradeTests
{
    /// <summary>
    /// 安装、重载、同版本升级后旧上下文回收且不登记待重启
    /// </summary>
    /// <remarks>
    /// 升级前先把重载阶段留下的垃圾清干净，让升级判定不受上一次垃圾回收时机的影响。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SameVersionUpgrade_ReclaimsOldContext_WithoutPendingRestart(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot, cancellationToken: cancellationToken);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using (var first = await TestHelpers.PackStagingAsync(FurionOpenApiPluginTestHost.PluginId, cancellationToken: cancellationToken))
            {
                await Assert.That(await registry.TryInstallBundledAsync(first, cancellationToken)).IsTrue();
            }

            var reloaded = await registry.ReloadAsync(FurionOpenApiPluginTestHost.PluginId, null, cancellationToken);
            await Assert.That(reloaded).HasSingleItem();
            await Assert.That(reloaded[0].State).IsEqualTo(FurionPluginState.Enabled);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            Assembly? oldAssembly = pluginHost.GetAssembly(FurionOpenApiPluginTestHost.PluginId);
            await Assert.That(oldAssembly).IsNotNull();
            var oldContext = new WeakReference(AssemblyLoadContext.GetLoadContext(oldAssembly!)!);
            oldAssembly = null;

            TestHelpers.ForceFullCollection();
            TestHelpers.ForceFullCollection();
            await using var upgrade = await TestHelpers.PackStagingAsync(FurionOpenApiPluginTestHost.PluginId, cancellationToken: cancellationToken);

            var upgraded = await registry.UpgradeAsync(
                upgrade,
                new FurionInstallOptions { ChannelTrusted = true, AllowUnsigned = true },
                cancellationToken);

            await Assert.That(upgraded).HasSingleItem();
            await Assert.That(upgraded[0].State).IsEqualTo(FurionPluginState.Enabled);
            await TestHelpers.WaitForUnloadAsync(oldContext, TimeSpan.FromSeconds(20), cancellationToken);
            await Assert.That(oldContext.IsAlive).IsFalse();
            await Assert.That(registry.PendingRestarts).IsEmpty();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }
}
