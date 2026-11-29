// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 升级与重载等待旧副本回收的上限测试
/// </summary>
/// <remarks>
/// 旧副本装载上下文被钉住时，升级与重载只能有界等待。
/// 超过上限后继续走各自路径，不能把管理面阻塞到回收窗口结束。
/// </remarks>
public sealed class FurionPluginRegistryReclamationWaitTests
{
    /// <summary>
    /// 被钉住的旧副本入口程序集
    /// </summary>
    /// <remarks>
    /// 静态字段持有程序集，装载上下文因此无法回收。
    /// </remarks>
    private static Assembly? s_pinnedAssembly;

    /// <summary>
    /// 验证重载等待旧副本回收有界，回收不了时登记待重启并继续服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReloadAsync_ReplacedCopyNotReclaimed_ReturnsWithinBoundedWait(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(CreateOptions());
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;
        var stopwatch = Stopwatch.StartNew();

        var chain = await testContext.Registry.ReloadAsync("demo", null, cancellationToken);

        stopwatch.Stop();
        await Assert.That(chain).HasSingleItem();
        await Assert.That(chain[0].State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(6)).IsTrue()
            .Because($"Reload must not wait for the whole reclamation window when the replaced copy is pinned, but took {stopwatch.Elapsed}.");
        await Assert.That(testContext.Ledger.GetRestarts()).Contains(entry =>
            entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUnload);
    }

    /// <summary>
    /// 验证升级等待旧副本回收有界，回收不了时暂存新副本待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Category(FurionTestCategories.Scale)]
    [Category(FurionTestCategories.GcTiming)]
    public async Task UpgradeAsync_ReplacedCopyNotReclaimed_StagesUpgradeWithinBoundedWait(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(CreateOptions());
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;
        var stopwatch = Stopwatch.StartNew();

        var chain = await testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")), null, cancellationToken);

        stopwatch.Stop();
        await Assert.That(chain).HasSingleItem();
        await Assert.That(chain[0].Manifest.Version).IsEqualTo("1.0.0")
            .Because("The previous version keeps serving until the staged upgrade applies at startup.");
        await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(6)).IsTrue()
            .Because($"Upgrade must not wait for the whole reclamation window when the replaced copy is pinned, but took {stopwatch.Elapsed}.");
        await Assert.That(testContext.Storage.PendingUpgradeExists("demo")).IsTrue();
        await Assert.That(testContext.Ledger.GetRestarts()).Contains(entry =>
            entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
    }

    /// <summary>
    /// 创建测试配置
    /// </summary>
    /// <remarks>
    /// 回收窗口缩到 8 秒，仍然明显长于等待上限。
    /// </remarks>
    /// <returns>大脑配置</returns>
    private static FurionOptions CreateOptions() => new()
    {
        PluginHost = new FurionPluginHostOptions
        {
            PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            UnloadTimeout = TimeSpan.FromSeconds(8)
        }
    };

    /// <summary>
    /// 把测试插件装进一个被静态字段钉住的可回收装载上下文
    /// </summary>
    /// <returns>清空钉住并卸载上下文的句柄</returns>
    private static PinnedLoadContext PinLoadContext()
    {
        var loadContext = new AssemblyLoadContext("pinned-reclamation-wait", isCollectible: true);
        s_pinnedAssembly = loadContext.LoadFromAssemblyPath(
            Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.dll"));
        return new PinnedLoadContext(loadContext);
    }

    /// <summary>
    /// 被钉住的装载上下文句柄
    /// </summary>
    /// <param name="Context">装载上下文</param>
    private sealed record PinnedLoadContext(AssemblyLoadContext Context) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            s_pinnedAssembly = null;
            Context.Unload();
        }
    }
}
