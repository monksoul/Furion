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
    /// 静态字段持有程序集，装载上下文不随卸载回收。
    /// </remarks>
    private static Assembly? s_pinnedAssembly;

    /// <summary>
    /// 验证重载有界等待旧副本回收并登记待重启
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
    /// 验证升级有界等待旧副本回收并暂存新副本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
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
    /// 验证终结器挂死时升级仍在有界等待内返回并暂存新副本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Category(FurionTestCategories.GcTiming)]
    public async Task UpgradeAsync_HungFinalizer_ReturnsWithinBoundedWait(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(CreateOptions());
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;
        HungFinalizer.StartAndBlock();
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var upgrade = testContext.Registry.UpgradeAsync(
                TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")), null, cancellationToken);
            var completed = await Task.WhenAny(upgrade, Task.Delay(TimeSpan.FromSeconds(20), cancellationToken));

            stopwatch.Stop();
            await Assert.That(completed).IsSameReferenceAs(upgrade)
                .Because("a hung finalizer must not block the upgrade beyond its bounded wait.");
            var chain = await upgrade;
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(15)).IsTrue()
                .Because($"the reclamation wait must be bounded by its own budget, but took {stopwatch.Elapsed}.");
            await Assert.That(chain[0].Manifest.Version).IsEqualTo("1.0.0");
            await Assert.That(testContext.Storage.PendingUpgradeExists("demo")).IsTrue();
        }
        finally
        {
            HungFinalizer.Release();
        }
    }

    /// <summary>
    /// 创建测试配置
    /// </summary>
    /// <remarks>
    /// 回收窗口 8 秒，明显长于等待上限。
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
    /// 把测试插件装入被钉住的可回收装载上下文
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

    /// <summary>
    /// 让终结器线程挂死的测试对象
    /// </summary>
    private static class HungFinalizer
    {
        /// <summary>
        /// 终结器放行信号
        /// </summary>
        private static readonly ManualResetEventSlim s_release = new(false);

        /// <summary>
        /// 终结器是否已进入
        /// </summary>
        private static int s_entered;

        /// <summary>
        /// 创建对象并等到终结器进入挂起状态
        /// </summary>
        public static void StartAndBlock()
        {
            _ = new BlockingFinalizer();
            GC.Collect();
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (Volatile.Read(ref s_entered) == 0 && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(10); // furion-wait-discipline-ignore: 有界轮询等待终结器进入 | 为何有界: 2 秒 deadline 上界，超出即返回
            }
        }

        /// <summary>
        /// 放行终结器
        /// </summary>
        public static void Release() => s_release.Set();

        /// <summary>
        /// 终结时挂起的对象
        /// </summary>
        private sealed class BlockingFinalizer
        {
            /// <summary>
            /// 终结器
            /// </summary>
            ~BlockingFinalizer()
            {
                _ = Interlocked.Exchange(ref s_entered, 1);
                _ = s_release.Wait(TimeSpan.FromSeconds(30));
            }
        }
    }

    /// <summary>
    /// 验证文件锁超时不登记重启，只有装载上下文未回收才登记
    /// </summary>
    [Test]
    public async Task RestartReasonForFileOutcome_TimeoutDoesNotRequireRestart()
    {
        await Assert.That(FurionPluginReclamationCoordinator.RestartReasonForFileOutcome(FurionReclamationOutcome.ContextNotReclaimed))
            .IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
        await Assert.That(FurionPluginReclamationCoordinator.RestartReasonForFileOutcome(FurionReclamationOutcome.Timeout)).IsNull()
            .Because("a file lock is retried by the periodic sweeper and does not need a host restart");
        await Assert.That(FurionPluginReclamationCoordinator.RestartReasonForFileOutcome(FurionReclamationOutcome.NothingToRemove)).IsNull();
        await Assert.That(FurionPluginReclamationCoordinator.RestartReasonForFileOutcome(FurionReclamationOutcome.Removed)).IsNull();
    }
}
