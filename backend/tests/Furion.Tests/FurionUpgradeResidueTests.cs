// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Plugins.Storage;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Routing;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件升级与重载后的残留与待重启测试
/// </summary>
/// <remarks>
/// 与串行宿主资源用例共用一把锁，运行时独占宿主资源。
/// 升级与重载必须等旧副本装载上下文回收，未回收就登记待重启。
/// 部分用例人工锚定装载上下文，模拟自身请求钉住旧副本。
/// </remarks>
public sealed class FurionUpgradeResidueTests
{
    /// <summary>
    /// 被测插件标识
    /// </summary>
    private const string PluginId = "upgrade-residue-plugin";

    /// <summary>
    /// 验证旧上下文锚定无法回收时升级暂存待重启并保留旧版
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_OldContextAnchored_StagesPendingRestartAndKeepsPreviousVersion(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            ConfigureShortTimeouts(options);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;

        AssemblyLoadContext? anchor = null;
        try
        {
            using var package = CreatePluginPackage("1.0.0");
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);

            anchor = AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!;

            using var upgradePackage = CreatePluginPackage("1.1.0");
            var deferredChain = await UpgradeWhileAnchoredAsync(registry, upgradePackage, anchor, cancellationToken);

            var current = (await Assert.That(deferredChain).HasSingleItem())!;
            await Assert.That(current.State).IsEqualTo(FurionPluginState.Enabled);
            await Assert.That(current.Manifest.Version.ToString()).IsEqualTo("1.0.0");

            var pending = (await Assert.That(registry.PendingRestarts).HasSingleItem(restart => restart.PluginId == PluginId))!;
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUpgrade);
            await Assert.That(pending.Version).IsEqualTo("1.1.0");

            var pendingManifest = Path.Combine(Path.GetDirectoryName(current.InstallPath)!, ".pending-upgrade", PluginId, FurionDefaults.ManifestFileName);
            await Assert.That(File.Exists(pendingManifest)).IsTrue().Because("The new copy must be staged in the pending-upgrade directory.");

            var backupRoot = Path.Combine(Path.GetDirectoryName(current.InstallPath)!, ".backup");
            await Assert.That(!Directory.Exists(backupRoot) || Directory.GetDirectories(backupRoot).Length == 0).IsTrue().Because("The deferred upgrade must not keep a backup directory.");
        }
        finally
        {
            anchor = null;
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
    }

    /// <summary>
    /// 验证重启后自动应用待重启升级并清空暂存与备份
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PendingUpgrade_OnRestart_AppliesNewVersionAndCleansStaging(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                using var package = CreatePluginPackage("1.0.0");
                await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

                using var upgrade = CreatePluginPackage("1.1.0");
                var manifest = FurionPluginPackageReader.ReadManifest(upgrade);
                upgrade.Position = 0;
                var staging = Path.Combine(directory, new FurionOptions().PluginHost.InstallDirectory, ".pending-upgrade", PluginId);
                FurionPluginPackageReader.ExtractTo(upgrade, staging, long.MaxValue, cancellationToken);
                TestHelpers.WriteStagedUpgradeIntegrity(testContext.Options, directory, PluginId, staging);
                testContext.Ledger.RegisterRestart(PluginId, manifest.Version, FurionDefaults.PendingRestartReasonUpgrade);
            }

            using (var restarted = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await ((IFurionPluginRegistryLifecycle)restarted.Registry).ActivatePendingAsync(cancellationToken);

                var record = restarted.Registry.Find(PluginId)!;
                await Assert.That(record.Manifest.Version.ToString()).IsEqualTo("1.1.0");
                await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
                await Assert.That((await Assert.That(restarted.Host.Activated).HasSingleItem())!).IsEqualTo(PluginId);
                await Assert.That(restarted.Registry.PendingRestarts).IsEmpty();

                var pluginRoot = Path.Combine(directory, new FurionOptions().PluginHost.InstallDirectory);
                await Assert.That(Directory.Exists(Path.Combine(pluginRoot, ".pending-upgrade"))).IsFalse();
                await Assert.That(Directory.Exists(Path.Combine(pluginRoot, ".backup"))).IsFalse();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证旧上下文锚定时重载登记待重启且不报泄漏
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_OldContextAnchored_ResidueReportAttributesNoLeakToNewCopy(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            ConfigureShortTimeouts(options);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var residueDiagnoser = furionApp.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>();

        AssemblyLoadContext? anchor = null;
        WeakReference loadContext = null!;
        try
        {
            using var package = CreatePluginPackage("1.0.0");
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            anchor = AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!;
            loadContext = new WeakReference(anchor);

            await ReloadWhileAnchoredAsync(registry, anchor, cancellationToken);

            var pending = (await Assert.That(registry.PendingRestarts).HasSingleItem(restart => restart.PluginId == PluginId))!;
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
            var report = residueDiagnoser.Find(PluginId);
            await Assert.That(report).IsNotNull();
            await Assert.That(report!.Status).IsEqualTo(FurionPluginResidueStatus.RestartPending);
            await Assert.That(report.LoadContextReclaimed).IsFalse();
            await Assert.That(report.Leaks).IsEmpty();
        }
        finally
        {
            anchor = null;
            await PluginResidueAssertions.AssertCollectedAsync(loadContext, "The replaced load context was not collected after the anchor was released.", cancellationToken);
        }
    }

    /// <summary>
    /// 验证升级暂存失败回滚旧版且不删除已恢复目录
    /// </summary>
    /// <remarks>
    /// 穿越条目的升级包在暂存解包时被拒绝。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_StageFailure_RollsBackToOldVersion_RestoredFilesSurvivePendingDiscard(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;

        AssemblyLoadContext? anchor = null;
        WeakReference loadContext = null!;
        string installPath = null!;
        try
        {
            using var package = CreatePluginPackage("1.0.0");
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            installPath = (await Assert.That(chain).HasSingleItem())!.InstallPath;

            anchor = AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!;
            loadContext = new WeakReference(anchor);

            using var upgradePackage = CreateTraversalPackage("2.0.0");
            var exception = (await Assert.That(async () => await UpgradeWhileAnchoredAsync(registry, upgradePackage, anchor, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
            await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");

            var restored = registry.Find(PluginId)!;
            await Assert.That(restored.Manifest.Version.ToString()).IsEqualTo("1.0.0");
            await Assert.That(restored.State).IsEqualTo(FurionPluginState.Enabled);
            await Assert.That(Directory.Exists(installPath)).IsTrue();
            await Assert.That(File.Exists(Path.Combine(installPath, "Furion.TestPlugin.dll"))).IsTrue();
            var pluginType = runtimeHost.GetAssembly(PluginId)!.GetType("Furion.TestPlugin.FurionTestPlugin", throwOnError: true)!;
            await Assert.That((int)pluginType.GetMethod("Add")!.Invoke(null, [2, 3])!).IsEqualTo(5);
        }
        finally
        {
            anchor = null;
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await PluginResidueAssertions.AssertCollectedAsync(loadContext, "The replaced load context was not collected after the anchor was released.", cancellationToken);
        await AssertInstallPathSurvivesAsync(installPath, cancellationToken);
        await Assert.That(registry.Find(PluginId)!.Manifest.Version.ToString()).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证新副本激活被隔离时回滚旧版且不删除已恢复目录
    /// </summary>
    /// <remarks>
    /// 升级包入口插件的 <c>StartAsync</c> 抛异常。
    /// 新副本激活被隔离，旧版保持可用。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    [Category(FurionTestCategories.GcTiming)]
    public async Task Upgrade_ActivationFailure_RollsBackToOldVersion_RestoredFilesSurvivePendingDiscard(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;

        string installPath = null!;
        using var package = CreatePluginPackage("1.0.0");
        var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        installPath = (await Assert.That(chain).HasSingleItem())!.InstallPath;

        using var upgradePackage = CreateFailingActivationPackage("2.0.0");
        var exception = (await Assert.That(async () => await registry.UpgradeAsync(upgradePackage, null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.activation_failed");

        var restored = registry.Find(PluginId)!;
        await Assert.That(restored.Manifest.Version.ToString()).IsEqualTo("1.0.0");
        await Assert.That(restored.State is FurionPluginState.Enabled).IsTrue();
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(installPath, "Furion.TestPlugin.dll"))).IsTrue();
        var pluginType = runtimeHost.GetAssembly(PluginId)!.GetType("Furion.TestPlugin.FurionTestPlugin", throwOnError: true)!;
        await Assert.That((int)pluginType.GetMethod("Add")!.Invoke(null, [2, 3])!).IsEqualTo(5);

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await AssertInstallPathSurvivesAsync(installPath, cancellationToken);
        await Assert.That(registry.Find(PluginId)!.Manifest.Version.ToString()).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证释放锚后清扫撤销待重启登记并恢复启用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_AfterAnchoredReloadContextReclaimed_RevokesPendingRestartAndUnblocksEnable(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            ConfigureShortTimeouts(options);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;

        AssemblyLoadContext? anchor = null;
        try
        {
            using var package = CreatePluginPackage("1.0.0");
            var installed = (await Assert.That(await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
            await Assert.That(installed.State is FurionPluginState.Enabled).IsTrue();

            anchor = AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!;

            await ReloadWhileAnchoredAsync(registry, anchor, cancellationToken);

            var pending = (await Assert.That(registry.PendingRestarts).HasSingleItem(restart => restart.PluginId == PluginId))!;
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
        }
        finally
        {
            anchor = null;
        }

        await AssertPendingRestartRevokedAsync(registry, cancellationToken);

        var enabled = await registry.EnableAsync(PluginId, cancellationToken);
        await Assert.That((await Assert.That(enabled).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId);
    }

    /// <summary>
    /// 验证存在打开的事件流时仍原地升级并断开流
    /// </summary>
    /// <remarks>
    /// 事件流是长连接，不占用升级前的在途请求排空。
    /// 升级开始时断开该流，客户端自行重连。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    [Category(FurionTestCategories.GcTiming)]
    public async Task Upgrade_WithOpenEventStream_UpgradesInPlaceAndDisconnectsTheStream(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            ConfigureShortTimeouts(options);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
        });
        var registry = furionApp.Registry;
        var tracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();

        using var package = CreatePluginPackage("1.0.0");
        await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var handle = tracker.Register(PluginId, CreateEventStreamContext());
        try
        {
            using var upgradePackage = CreatePluginPackage("1.1.0");
            var chain = await registry.UpgradeAsync(upgradePackage, null, cancellationToken);

            var current = (await Assert.That(chain).HasSingleItem())!;
            await Assert.That(current.Manifest.Version.ToString()).IsEqualTo("1.1.0");
            await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId);
            await Assert.That(handle.Cancellation.Token).IsCancellationRequested();
        }
        finally
        {
            tracker.Release(PluginId, handle);
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
    }

    /// <summary>
    /// 验证存在打开的事件流时停用不登记待重启
    /// </summary>
    /// <remarks>
    /// 长连接被断开后客户端自行重连，不占用停用后的在途请求宽限。
    /// 停用立即生效，待重启清单不出现这个插件。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_WithOpenEventStream_DoesNotRegisterPendingRestart(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var tracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();

        using var package = CreatePluginPackage("1.0.0");
        await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = registry.Find(PluginId)!;
        var handle = tracker.Register(PluginId, CreateEventStreamContext());
        try
        {
            await runtimeHost.DeactivateAsync(record, FurionDiscoveryRetireReason.Uninstalled, cancellationToken);

            await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId);
            await Assert.That(handle.Cancellation.Token).IsCancellationRequested();
        }
        finally
        {
            tracker.Release(PluginId, handle);
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
    }

    /// <summary>
    /// 验证清扫与暂存待重启的升级并发时旧版完整恢复
    /// </summary>
    /// <remarks>
    /// 升级等待旧上下文回收期间，周期清扫不得删除回滚备份。
    /// 旧版本文件原样回到安装目录。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_ConcurrentWithDeferredUpgrade_RestoresPreviousVersionFromBackup(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            ConfigureShortTimeouts(options);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(2);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var lifecycle = (IFurionPluginRegistryLifecycle)registry;

        AssemblyLoadContext? anchor = null;
        try
        {
            using var package = CreatePluginPackage("1.0.0");
            var installed = (await Assert.That(await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
            var installPath = installed.InstallPath;
            anchor = AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!;

            using var upgradePackage = CreatePluginPackage("1.1.0");
            var upgrade = Task.Run(() => UpgradeWhileAnchoredAsync(registry, upgradePackage, anchor, cancellationToken), cancellationToken);
            var sweeps = 0;
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
            while (!upgrade.IsCompleted && DateTime.UtcNow < deadline)
            {
                await lifecycle.SweepPendingCleanupAsync(cancellationToken);
                sweeps++;
                await Task.Delay(20, cancellationToken);
            }

            var chain = await upgrade.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            await Assert.That(sweeps > 0).IsTrue();
            var current = (await Assert.That(chain).HasSingleItem())!;
            await Assert.That(current.Manifest.Version.ToString()).IsEqualTo("1.0.0");
            await Assert.That(Directory.Exists(installPath)).IsTrue().Because("A periodic sweep must not remove the rollback backup that the deferred upgrade restores the previous version from.");
            var restored = FurionPluginManifestParser.Parse(await File.ReadAllTextAsync(Path.Combine(installPath, FurionDefaults.ManifestFileName), cancellationToken));
            await Assert.That(restored.Version.ToString()).IsEqualTo("1.0.0");
            await Assert.That(registry.PendingRestarts).Contains(restart => restart.PluginId == PluginId && restart.Reason == FurionDefaults.PendingRestartReasonUpgrade);
            var pendingManifest = Path.Combine(Path.GetDirectoryName(installPath)!, ".pending-upgrade", PluginId, FurionDefaults.ManifestFileName);
            await Assert.That(File.Exists(pendingManifest)).IsTrue();
        }
        finally
        {
            anchor = null;
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
    }

    /// <summary>
    /// 验证自身升级的发起请求在途时原地升级且不登记待重启
    /// </summary>
    /// <remarks>
    /// 发起请求在升级返回前保持未结束。
    /// 在途计数排除发起请求，升级立即执行且不登记卸载待重启。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_InitiatorRequestInFlight_UpgradesInPlaceWithoutPendingRestart(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var tracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();
        var accessor = furionApp.App.Services.GetRequiredService<IHttpContextAccessor>();

        using var package = CreatePluginPackage("1.0.0");
        await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var initiator = tracker.Register(PluginId, new DefaultHttpContext());
        accessor.HttpContext = CreateInitiatorContext(initiator.Id);
        try
        {
            var upgradeFinished = 0;
            var observedPending = new ConcurrentBag<string>();
            var poller = Task.Run(async () =>
            {
                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
                while (Volatile.Read(ref upgradeFinished) == 0 && DateTime.UtcNow < deadline)
                {
                    foreach (var entry in registry.PendingRestarts)
                    {
                        observedPending.Add(entry.PluginId + ":" + entry.Reason);
                    }

                    await Task.Delay(20, cancellationToken);
                }
            }, cancellationToken);

            using var upgradePackage = CreatePluginPackage("1.1.0");
            var chain = await registry.UpgradeAsync(upgradePackage, null, cancellationToken);
            Volatile.Write(ref upgradeFinished, 1);
            await poller.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            var current = (await Assert.That(chain).HasSingleItem())!;
            await Assert.That(current.Manifest.Version.ToString()).IsEqualTo("1.1.0");
            await Assert.That(observedPending).DoesNotContain(PluginId + ":" + FurionDefaults.PendingRestartReasonUnload);
            await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId);
            await Assert.That(initiator.Cancellation.Token).IsNotCancellationRequested();
            var endpoints = furionApp.App.Services.GetRequiredService<FurionPluginEndpointDataSource>();
            var route = $"/furion/{PluginId}/furion-test-hello";
            await Assert.That(endpoints.Endpoints.OfType<RouteEndpoint>()
                    .Any(candidate => string.Equals(candidate.RoutePattern.RawText, route, StringComparison.Ordinal))).IsTrue()
                .Because("an in-place self upgrade must keep the new generation's endpoints after deferred release.");
        }
        finally
        {
            accessor.HttpContext = null;
            tracker.Release(PluginId, initiator);
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
    }

    /// <summary>
    /// 验证自身重载后旧上下文被回收且不登记待重启
    /// </summary>
    /// <remarks>
    /// 重载由插件自己的请求发起，旧上下文不得留到宿主重启。
    /// 请求结束后旧上下文被回收，待重启清单没有这个插件。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_InitiatorRequestInFlight_ReleasesPreviousContextWithoutPendingRestart(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: ConfigureShortTimeouts);
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var tracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();
        var accessor = furionApp.App.Services.GetRequiredService<IHttpContextAccessor>();
        var dynamicRegistry = furionApp.App.Services.GetRequiredService<FurionDynamicServiceRegistry>();

        using var package = CreatePluginPackage("1.0.0");
        await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var previousContext = new WeakReference(AssemblyLoadContext.GetLoadContext(runtimeHost.GetAssembly(PluginId)!)!);

        var initiator = tracker.Register(PluginId, new DefaultHttpContext());
        accessor.HttpContext = CreateInitiatorContext(initiator.Id);
        try
        {
            await registry.ReloadAsync(PluginId, null, cancellationToken);

            await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId);
            await Assert.That(runtimeHost.GetAssembly(PluginId)).IsNotNull();
            await Assert.That(initiator.Cancellation.Token).IsNotCancellationRequested();
        }
        finally
        {
            accessor.HttpContext = null;
            tracker.Release(PluginId, initiator);
        }

        await PluginResidueAssertions.AssertCollectedAsync(previousContext, "The previous load context was not collected after a self-initiated reload.", cancellationToken);
        var currentAssembly = runtimeHost.GetAssembly(PluginId);
        await Assert.That(currentAssembly).IsNotNull();
        var currentProbeType = currentAssembly!.GetType("Furion.TestPlugin.ContainerDisposeProbe", throwOnError: true)!;
        await Assert.That(dynamicRegistry.GetPluginService(PluginId, currentProbeType)).IsNotNull()
            .Because("a self-initiated reload must keep the new generation's plugin-scoped services resolvable after deferred release.");
        var eventBus = furionApp.App.Services.GetRequiredService<IFurionEventBus>();
        var subscriptions = eventBus.GetSubscriptions(new FurionEventSubscriptionQuery { PluginId = PluginId });
        await Assert.That(subscriptions).IsNotEmpty()
            .Because("a self-initiated reload must keep the new generation's event subscriptions after deferred release.");
        var endpoints = furionApp.App.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        var endpoint = $"/furion/{PluginId}/furion-test-hello";
        await Assert.That(endpoints.Endpoints.OfType<RouteEndpoint>()
                .Any(candidate => string.Equals(candidate.RoutePattern.RawText, endpoint, StringComparison.Ordinal))).IsTrue()
            .Because("a self-initiated reload must keep the new generation's endpoints after deferred release.");
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await registry.UninstallAsync(PluginId, null, cancellationToken);
        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
    }

    /// <summary>
    /// 验证驱逐其他插件缓存不清空本插件端点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Eviction_OtherPlugin_KeepsPluginEndpointCache(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp();
        using var package = CreatePluginPackage("1.0.0");
        await furionApp.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        try
        {
            var endpoints = furionApp.App.Services.GetRequiredService<FurionPluginEndpointDataSource>();
            var route = $"/furion/{PluginId}/furion-test-hello";
            await Assert.That(endpoints.Endpoints.OfType<RouteEndpoint>()
                    .Any(candidate => string.Equals(candidate.RoutePattern.RawText, route, StringComparison.Ordinal))).IsTrue();

            FurionHostRoutingCacheEviction.Evict(furionApp.App.Services, "other-plugin");

            await Assert.That(endpoints.Endpoints.OfType<RouteEndpoint>()
                    .Any(candidate => string.Equals(candidate.RoutePattern.RawText, route, StringComparison.Ordinal))).IsTrue()
                .Because("evicting another plugin must not clear this plugin's endpoint list.");
        }
        finally
        {
            await furionApp.Registry.UninstallAsync(PluginId, null, cancellationToken);
            await furionApp.Registry.DrainReclamationsAsync(PluginId, cancellationToken);
        }
    }

    /// <summary>
    /// 构造发起方请求上下文
    /// </summary>
    /// <param name="requestId">在途请求序号</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateInitiatorContext(long requestId)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata(PluginId)),
            "initiator"));
        context.Items[FurionPluginRequestTrackingMiddleware.RequestIdentityItemKey] = requestId;
        return context;
    }

    /// <summary>
    /// 创建声明事件流响应的请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateEventStreamContext()
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ProducesResponseTypeMetadata(StatusCodes.Status200OK, typeof(string), ["text/event-stream"])),
            "event-stream"));
        return context;
    }

    /// <summary>
    /// 设置较短的启动、关停与卸载超时
    /// </summary>
    /// <param name="options">大脑配置</param>
    private static void ConfigureShortTimeouts(FurionOptions options)
    {
        options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(2);
        options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(2);
        options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(15);
        options.PluginHost.UnloadPollInterval = TimeSpan.FromMilliseconds(50);
    }

    /// <summary>
    /// 锚定装载上下文时执行升级
    /// </summary>
    /// <remarks>
    /// 旧副本被锚定无法当场回收，升级暂存待重启并返回旧版记录。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="package">升级包流</param>
    /// <param name="anchor">被锚定的插件装载上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>升级链，锚定时为旧版记录</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<IReadOnlyList<FurionPluginRecord>> UpgradeWhileAnchoredAsync(IFurionPluginRegistry registry, Stream package, AssemblyLoadContext anchor, CancellationToken cancellationToken)
    {
        try
        {
            return await registry.UpgradeAsync(package, null, cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
        finally
        {
            _ = anchor.Name;
        }
    }

    /// <summary>
    /// 锚定装载上下文时执行重载
    /// </summary>
    /// <remarks>
    /// 调用方保持人工根存活到回收窗口期满。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="anchor">被锚定的插件装载上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task ReloadWhileAnchoredAsync(IFurionPluginRegistry registry, AssemblyLoadContext anchor, CancellationToken cancellationToken)
    {
        await registry.ReloadAsync(PluginId, null, cancellationToken);

        var reclaim = registry.DrainReclamationsAsync(PluginId, cancellationToken);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!reclaim.IsCompleted && DateTime.UtcNow < deadline)
        {
            _ = anchor.Name;
            await Task.Delay(50, cancellationToken);
        }

        await reclaim.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
    }

    /// <summary>
    /// 确认已恢复的安装目录与清单文件始终存在
    /// </summary>
    /// <remarks>
    /// 观察窗覆盖回收尾任务结束后的时点。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertInstallPathSurvivesAsync(string installPath, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            await Assert.That(Directory.Exists(installPath)).IsTrue().Because("The restored install path was deleted by a pending backup discard that the rollback should have canceled.");
            await Assert.That(File.Exists(Path.Combine(installPath, FurionDefaults.ManifestFileName))).IsTrue().Because("The restored manifest file was deleted by a pending backup discard that the rollback should have canceled.");
            await Task.Delay(100, cancellationToken);
        }
    }

    /// <summary>
    /// 反复触发周期清扫直到待重启登记被撤销
    /// </summary>
    /// <remarks>
    /// 单次清扫未必当场撤销登记，最多重试 30 秒。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertPendingRestartRevokedAsync(IFurionPluginRegistry registry, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            await ((IFurionPluginRegistryLifecycle)registry).SweepPendingCleanupAsync(cancellationToken);
            if (!registry.PendingRestarts.Any(restart => restart.PluginId == PluginId))
            {
                return;
            }

            await Task.Delay(500, cancellationToken);
        }

        Assert.Fail("The unload pending-restart entry was not revoked by the reconciliation sweep within the bounded wait.");
    }

    /// <summary>
    /// 构建含真实插件程序集的包
    /// </summary>
    /// <param name="version">清单版本</param>
    /// <returns>包流</returns>
    private static MemoryStream CreatePluginPackage(string version)
    {
        var manifest = new FurionPluginManifest
        {
            Id = PluginId,
            Name = PluginId + "-name",
            Version = version,
            Entry = "Furion.TestPlugin.dll",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/ping", Text = "pong", Anonymous = true }]
        };
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in new[] { "Furion.TestPlugin.dll", "Furion.TestPlugin.deps.json", "Furion.TestPlugin.Dependency.dll" })
            {
                WriteEntry(zip, file, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file)));
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 构建含目录穿越条目的升级包，暂存解包时被拒
    /// </summary>
    /// <param name="version">清单版本</param>
    /// <returns>包流</returns>
    private static MemoryStream CreateTraversalPackage(string version)
    {
        var manifest = new FurionPluginManifest
        {
            Id = PluginId,
            Name = PluginId + "-name",
            Version = version,
            Entry = "Furion.TestPlugin.dll"
        };
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            WriteEntry(zip, "../evil.txt", "x"u8.ToArray());
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 构建激活期必失败的升级包
    /// </summary>
    /// <remarks>
    /// 入口插件的 <c>StartAsync</c> 抛异常，新副本激活被隔离。
    /// </remarks>
    /// <param name="version">清单版本</param>
    /// <returns>包流</returns>
    private static MemoryStream CreateFailingActivationPackage(string version)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                public sealed class FailingPlugin : IFurionPlugin
                {
                    public System.Threading.Tasks.Task StartAsync(IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) =>
                        throw new System.InvalidOperationException("activation failure");

                    public System.Threading.Tasks.Task StopAsync(IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) =>
                        System.Threading.Tasks.Task.CompletedTask;
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "upgrade-failing", ["snippets/**"]);

            var manifest = new FurionPluginManifest
            {
                Id = PluginId,
                Name = PluginId + "-name",
                Version = version,
                Entry = entry
            };
            var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
                WriteEntry(zip, entry, File.ReadAllBytes(Path.Combine(directory, entry)));
                WriteEntry(zip, "Furion.Abstractions.dll", File.ReadAllBytes(typeof(IFurionPlugin).Assembly.Location));
            }

            stream.Position = 0;
            return stream;
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 写入包条目
    /// </summary>
    /// <param name="zip">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目字节</param>
    private static void WriteEntry(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using var target = entry.Open();
        target.Write(content, 0, content.Length);
    }
}
