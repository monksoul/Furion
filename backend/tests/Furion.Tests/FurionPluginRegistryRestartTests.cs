// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心生命周期测试
/// </summary>
/// <remarks>
/// 覆盖安装激活、启用停用、启动补激活、待清理记录和关停反激活。
/// 用例与同源宿主测试串行执行，否则会互相干扰。
/// </remarks>
public sealed class FurionPluginRegistryRestartTests
{
    /// <summary>
    /// 验证安装普通插件立即激活且无记录
    /// </summary>
    [Test]
    public async Task Install_RegularPlugin_ActivatesImmediately()
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        await Assert.That((await Assert.That(testContext.Host.Activated).HasSingleItem())!).IsEqualTo("a");
        await Assert.That(testContext.Registry.IsActive("a")).IsTrue();
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证安装普通插件保留已登记的待重启条目
    /// </summary>
    [Test]
    public async Task Install_RegularPlugin_KeepsUnloadRestartEntry()
    {
        using var testContext = new RegistryTestContext();
        testContext.Ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        await Assert.That((await Assert.That(testContext.Registry.PendingRestarts).HasSingleItem())!.PluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证周期清扫保留被隔离插件的待重启条目
    /// </summary>
    /// <remarks>
    /// 激活期超时被隔离的插件装载上下文保留到宿主重启，清扫不得撤销它的待重启条目。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_QuarantinedPlugin_KeepsUnloadRestartEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
        testContext.Host.Quarantined.Add("a");

        await testContext.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That((await Assert.That(testContext.Registry.PendingRestarts).HasSingleItem())!.PluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证停用被隔离插件保留待重启条目
    /// </summary>
    /// <remarks>
    /// 被隔离插件的装载上下文保留到宿主重启，停用不得撤销它的待重启条目。
    /// 条目丢失会让一键重启清单漏掉仍在内存里的插件副本。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task QuarantinedPlugin_DisableKeepsPendingRestartEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        testContext.Ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
        testContext.Host.Quarantined.Add("a");

        await testContext.Registry.DisableAsync("a", cancellationToken: cancellationToken);

        await Assert.That(testContext.Registry.PendingRestarts)
            .Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonUnload)
            .Because("disabling a quarantined plugin must keep its pending restart entry");
    }

    /// <summary>
    /// 验证禁用普通插件不产生记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_RegularPlugin_NoPending(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        await testContext.Registry.DisableAsync("a", cancellationToken: cancellationToken);
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证待重启条目可撤销时启用成功并清条目
    /// </summary>
    /// <remarks>
    /// 装载上下文已回收时启用撤销待重启条目并激活插件。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Enable_PendingRestart_RemovesEntryAndActivates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        await testContext.Registry.DisableAsync("a", cancellationToken: cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("a", cancellationToken);
        testContext.Ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonDisable);

        await testContext.Registry.EnableAsync("a", cancellationToken);

        await Assert.That(testContext.Registry.IsActive("a")).IsTrue();
        await Assert.That(testContext.Ledger.GetRestarts()).DoesNotContain(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonDisable);
    }

    /// <summary>
    /// 验证卸载文件删除失败时登记待清理记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_DeleteFails_RegistersPendingCleanup(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(storage: new FailingDeleteStorage(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory())));
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        await testContext.Registry.UninstallAsync("a", cancellationToken: cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("a", cancellationToken);
        await Assert.That((await Assert.That(testContext.Registry.PendingCleanup).HasSingleItem())!).IsEqualTo("a");
    }

    /// <summary>
    /// 验证可见性过滤隐藏已启用记录的禁用条目
    /// </summary>
    [Test]
    public async Task PendingRestarts_DisableEntryWithEnabledRecord_Hidden()
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        testContext.Ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonDisable);
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证可见性过滤隐藏无记录的禁用条目
    /// </summary>
    [Test]
    public async Task PendingRestarts_DisableEntryWithoutRecord_Hidden()
    {
        using var testContext = new RegistryTestContext();
        testContext.Ledger.RegisterRestart("ghost", "1.0.0", FurionDefaults.PendingRestartReasonDisable);
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证未安装插件的未回收待重启条目恒可见
    /// </summary>
    [Test]
    public async Task PendingRestarts_UninstallEntryWithoutRecord_Visible()
    {
        using var testContext = new RegistryTestContext();
        testContext.Ledger.RegisterRestart("gone", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
        await Assert.That((await Assert.That(testContext.Registry.PendingRestarts).HasSingleItem())!.PluginId).IsEqualTo("gone");
    }

    /// <summary>
    /// 验证大脑恒为已激活且空白标识抛参数异常
    /// </summary>
    [Test]
    public async Task IsActive_BrainAndBlank()
    {
        using var testContext = new RegistryTestContext();
        await Assert.That(testContext.Registry.IsActive(FurionDefaults.BrainId)).IsTrue();
        await Assert.That(testContext.Registry.IsActive("unknown")).IsFalse();
        var exception = (await Assert.That(() => testContext.Registry.IsActive(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证安装激活失败时记录失败并注销能力与订阅
    /// </summary>
    [Test]
    public async Task Install_ActivationFails_MarksFailedAndEvicts()
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.ActivateError = new InvalidOperationException("boom");
        var failed = 0;
        testContext.Bus.Subscribe<FurionPluginFailedEvent>((_, _) =>
        {
            failed++;
            return Task.CompletedTask;
        }, FurionDefaults.BrainId);
        var chain = await testContext.InstallAsync(TestHelpers.Manifest("a"));
        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(record.Failure).IsEqualTo(FurionDefaults.PluginActivationFailedCode + ": boom");
        await Assert.That(failed).IsEqualTo(1);
    }

    /// <summary>
    /// 验证宿主启动时把上次已启用的插件重新激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePending_OnStartup_ActivatesPersistedEnabledPlugins(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await testContext.InstallAsync(TestHelpers.Manifest("a"));
                await testContext.InstallAsync(TestHelpers.Manifest("b"));
            }

            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await ((IFurionPluginRegistryLifecycle)testContext.Registry).ActivatePendingAsync(cancellationToken);
                await Assert.That(testContext.Host.Activated).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
                await Assert.That(testContext.Registry.IsInstalled("a")).IsTrue();
                await Assert.That(testContext.Registry.IsInstalled("b")).IsTrue();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证启动激活跳过已在运行的插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePending_AlreadyActive_Skips(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        await ((IFurionPluginRegistryLifecycle)testContext.Registry).ActivatePendingAsync(cancellationToken);
        await Assert.That(testContext.Host.Activated).HasSingleItem();
    }

    /// <summary>
    /// 验证启动激活失败时记录失败并发布失败事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePending_ActivationFails_MarksFailedAndPublishesEvent(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await testContext.InstallAsync(TestHelpers.Manifest("b"));
            }

            using var current = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment));
            var failed = 0;
            current.Bus.Subscribe<FurionPluginFailedEvent>((_, _) =>
            {
                failed++;
                return Task.CompletedTask;
            }, FurionDefaults.BrainId);
            current.Host.ActivateError = new InvalidOperationException("boom");
            await ((IFurionPluginRegistryLifecycle)current.Registry).ActivatePendingAsync(cancellationToken);
            await Assert.That(current.Registry.Find("b")!.State).IsEqualTo(FurionPluginState.Failed);
            await Assert.That(failed).IsEqualTo(1);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证启动激活被取消时取消异常向上传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePending_CanceledActivation_Propagates(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await testContext.InstallAsync(TestHelpers.Manifest("b"));
            }

            using var current = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment));
            current.Host.ActivateError = new OperationCanceledException();
            await Assert.That(() => ((IFurionPluginRegistryLifecycle)current.Registry).ActivatePendingAsync(cancellationToken)).Throws<OperationCanceledException>();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证启动清扫删除遗留目录并移除记录条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepPendingCleanup_DeletesDirectoryAndClearsEntry(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), environment);
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment), storage: new FailingDeleteStorage(environment)))
            {
                await testContext.InstallAsync(TestHelpers.Manifest("a"));
                await testContext.Registry.UninstallAsync("a", cancellationToken: cancellationToken);
                await testContext.Registry.DrainReclamationsAsync("a", cancellationToken);
                await Assert.That((await Assert.That(testContext.Registry.PendingCleanup).HasSingleItem())!).IsEqualTo("a");
                await Assert.That(Directory.Exists(storage.GetInstallPath("a"))).IsTrue();
            }

            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment), storage: storage))
            {
                await ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken);
                await Assert.That(testContext.Registry.PendingCleanup).IsEmpty();
                await Assert.That(Directory.Exists(storage.GetInstallPath("a"))).IsFalse();
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证卸载时文件被锁定则在限时重试后延期记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_LockedFiles_RetriesThenDefersCleanup(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsWindows(), "An open file handle blocks deletion only on Windows; delete-failure retry and deferral are covered cross-platform by the FailingDeleteStorage and FlakyDeleteStorage tests.");
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), environment);
            using var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment), storage: storage);
            await testContext.InstallAsync(TestHelpers.Manifest("a"), new FurionInstallOptions { ActivateAfterInstall = false });
            var installPath = storage.GetInstallPath("a");
            var locked = Path.Combine(installPath, "a.dll");
            File.WriteAllText(locked, "x");
            using var handle = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None);

            await testContext.Registry.UninstallAsync("a", cancellationToken: cancellationToken);
            await testContext.Registry.DrainReclamationsAsync("a", cancellationToken);

            await Assert.That((await Assert.That(testContext.Registry.PendingCleanup).HasSingleItem())!).IsEqualTo("a");
            await Assert.That(Directory.Exists(installPath)).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证已重装插件的待清理条目被撤销且目录保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepPendingCleanup_ReinstalledPlugin_SkipsAndClearsEntry(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var storage = new FurionFileSystemPluginStorage(new FurionOptions(), environment);
            using var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment), storage: storage);
            await testContext.InstallAsync(TestHelpers.Manifest("a"), new FurionInstallOptions { ActivateAfterInstall = false });
            var installPath = storage.GetInstallPath("a");
            testContext.Ledger.RegisterCleanup("a");

            await ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken);

            await Assert.That(Directory.Exists(installPath)).IsTrue();
            await Assert.That(testContext.Registry.PendingCleanup).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证启动清扫删除失败时保留记录条目供下次重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepPendingCleanup_DeleteFails_KeepsEntryForRetry(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var flaky = new FlakyDeleteStorage(environment, 1);
            using var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment), storage: flaky);
            testContext.Ledger.RegisterCleanup("a");
            await ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken);
            await Assert.That((await Assert.That(testContext.Registry.PendingCleanup).HasSingleItem())!).IsEqualTo("a");
            await ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken);
            await Assert.That(testContext.Registry.PendingCleanup).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证启动清扫取消异常向上传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepPendingCleanup_Canceled_Propagates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(storage: new FailingDeleteStorage(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()), new OperationCanceledException()));
        testContext.Ledger.RegisterCleanup("a");
        await Assert.That(() => ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证宿主停止时按反拓扑停用全部已激活插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shutdown_DeactivatesActivePluginsInReverseOrder(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(withCatalog: true);
        testContext.Catalog.Add("b", TestHelpers.Manifest("b"));
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a", dependencies: ["b"]));
        await ((IFurionPluginRegistryLifecycle)testContext.Registry).ShutdownAsync(cancellationToken);
        await Assert.That(testContext.Host.Deactivated).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证宿主停止时停用异常向上传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shutdown_DeactivateError_Propagates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
        await testContext.InstallAsync(TestHelpers.Manifest("a"));
        testContext.Host.DeactivateError = new InvalidOperationException("boom");
        await Assert.That(() => ((IFurionPluginRegistryLifecycle)testContext.Registry).ShutdownAsync(cancellationToken)).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 删除先失败指定次数再成功的存储替身
    /// </summary>
    /// <remarks>
    /// 达到失败次数前每次删除抛 <see cref="IOException" />。
    /// </remarks>
    private sealed class FlakyDeleteStorage : IFurionPluginStorage
    {
        /// <summary>
        /// 内部存储
        /// </summary>
        private readonly IFurionPluginStorage _inner;

        /// <summary>
        /// 剩余失败次数
        /// </summary>
        private int _failuresRemaining;

        /// <summary>
        /// 初始化存储与剩余失败次数
        /// </summary>
        /// <param name="environment">宿主环境</param>
        /// <param name="failures">失败次数</param>
        public FlakyDeleteStorage(TestHelpers.FakeEnvironment environment, int failures)
        {
            _inner = new FurionFileSystemPluginStorage(new FurionOptions(), environment);
            _failuresRemaining = failures;
        }

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => _inner.GetInstallPath(pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => _inner.GetPendingUpgradePath(pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => _inner.StageAsync(pluginId, package, cancellationToken);

        /// <inheritdoc />
        /// <exception cref="IOException">失败次数未用尽时抛出</exception>
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            if (_failuresRemaining > 0)
            {
                _failuresRemaining--;
                throw new IOException("Delete blocked.");
            }

            return _inner.DeleteAsync(pluginId, cancellationToken);
        }

        /// <inheritdoc />
        public string? Backup(string pluginId) => _inner.Backup(pluginId);

        /// <inheritdoc />
        public void RestoreBackup(string pluginId, string? backupId) => _inner.RestoreBackup(pluginId, backupId);

        /// <inheritdoc />
        public void DiscardBackup(string? backupId) => _inner.DiscardBackup(backupId);

        /// <inheritdoc />
        public void HoldInstalledForPendingUpgrade(string pluginId) => _inner.HoldInstalledForPendingUpgrade(pluginId);

        /// <inheritdoc />
        public string? ApplyPendingUpgrade(string pluginId) => _inner.ApplyPendingUpgrade(pluginId);

        /// <inheritdoc />
        public void DiscardPendingUpgrade(string pluginId) => _inner.DiscardPendingUpgrade(pluginId);

        /// <inheritdoc />
        public bool PendingUpgradeExists(string pluginId) => _inner.PendingUpgradeExists(pluginId);
    }

    /// <summary>
    /// 验证启动补激活不删除新登记的待重启条目
    /// </summary>
    /// <remarks>
    /// 激活期新登记的契约冲突条目必须保留到宿主重启，不能在激活收尾时被清理。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePending_KeepsRestartRegisteredDuringActivation(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            var ledger = new FurionPendingLedger(options, new TestHelpers.FakeEnvironment(directory), NullLogger<FurionPendingLedger>.Instance);
            var host = new RestartRegisteringHost(ledger);
            using var testContext = new RegistryTestContext(options: options, ledger: ledger, tempDirectory: directory, host: host);
            await testContext.InstallAsync(TestHelpers.Manifest("contract-plugin"));
            testContext.Ledger.RemoveRestart("contract-plugin", FurionDefaults.PendingRestartReasonContract);

            await testContext.Registry.ActivatePendingAsync(cancellationToken);

            await Assert.That(host.ActivationCount).IsEqualTo(2);
            await Assert.That(testContext.Registry.PendingRestarts.Any(restart => string.Equals(restart.Reason, FurionDefaults.PendingRestartReasonContract, StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            try
            {
                TestHelpers.TryDeleteDirectory(directory, wait: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// 验证回收排空被取消时仍停用外部进程型插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shutdown_ReclamationDrainCanceled_StillStopsExternalProcesses(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            using var externalHost = new FurionExternalProcessHost(
                environment,
                options,
                NullLoggerFactory.Instance,
                NullLogger<FurionExternalProcessHost>.Instance,
                runtimeObservation: new FurionProcessRuntimeObservation(new FurionProcessIoProbe()));
            var storage = new BlockingDeleteStorage(new FurionFileSystemPluginStorage(options, environment));
            using var testContext = new RegistryTestContext(
                options: options,
                storage: storage,
                tempDirectory: directory,
                externalProcessHost: externalHost);
            testContext.Host.AssemblyResolver = _ => typeof(FurionPluginRegistryRestartTests).Assembly;
            await testContext.InstallAsync(TestHelpers.Manifest("external-stop"));
            _ = await testContext.Registry.UninstallAsync("external-stop", null, cancellationToken);
            storage.BlockDeletes = true;
            using var canceled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            canceled.CancelAfter(TimeSpan.FromMilliseconds(250));

            var shutdown = ((IFurionPluginRegistryLifecycle)testContext.Registry).ShutdownAsync(canceled.Token);
            var completed = await Task.WhenAny(shutdown, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
            storage.Release();

            await Assert.That(completed).IsSameReferenceAs(shutdown)
                .Because("shutdown must continue after the reclamation drain is canceled.");
            await shutdown;
            await Assert.That(externalHost.StopAllCallCount).IsEqualTo(1)
                .Because("external plugin processes must still be stopped when the reclamation drain is canceled.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 删除可阻塞的文件存储
    /// </summary>
    /// <remarks>
    /// <see cref="BlockDeletes"/> 为真时删除一直等到 <see cref="Release"/> 释放。
    /// </remarks>
    /// <param name="inner">内部文件存储</param>
    private sealed class BlockingDeleteStorage(IFurionPluginStorage inner) : IFurionPluginStorage
    {
        /// <summary>
        /// 删除放行信号
        /// </summary>
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 是否阻塞删除
        /// </summary>
        public bool BlockDeletes { get; set; }

        /// <summary>
        /// 放行删除
        /// </summary>
        public void Release() => _release.TrySetResult();

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => inner.GetInstallPath(pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => inner.GetPendingUpgradePath(pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => inner.StageAsync(pluginId, package, cancellationToken);

        /// <inheritdoc />
        public async Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            if (BlockDeletes)
            {
                await _release.Task.WaitAsync(cancellationToken);
            }

            await inner.DeleteAsync(pluginId, cancellationToken);
        }

        /// <inheritdoc />
        public string? Backup(string pluginId) => inner.Backup(pluginId);

        /// <inheritdoc />
        public void RestoreBackup(string pluginId, string? backupId) => inner.RestoreBackup(pluginId, backupId);

        /// <inheritdoc />
        public void DiscardBackup(string? backupId) => inner.DiscardBackup(backupId);

        /// <inheritdoc />
        public void HoldInstalledForPendingUpgrade(string pluginId) => inner.HoldInstalledForPendingUpgrade(pluginId);

        /// <inheritdoc />
        public string? ApplyPendingUpgrade(string pluginId) => inner.ApplyPendingUpgrade(pluginId);

        /// <inheritdoc />
        public void DiscardPendingUpgrade(string pluginId) => inner.DiscardPendingUpgrade(pluginId);

        /// <inheritdoc />
        public bool PendingUpgradeExists(string pluginId) => inner.PendingUpgradeExists(pluginId);
    }

    /// <summary>
    /// 激活期登记契约冲突待重启条目的假宿主
    /// </summary>
    /// <param name="ledger">待重启台账</param>
    private sealed class RestartRegisteringHost(FurionPendingLedger ledger) : IFurionPluginHost
    {
        /// <summary>
        /// 激活次数
        /// </summary>
        public int ActivationCount { get; private set; }

        /// <inheritdoc />
        public Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            ActivationCount++;
            ledger.RegisterRestart(record.PluginId, record.Manifest.Version, FurionDefaults.PendingRestartReasonContract);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken) => ActivateAsync(record, cancellationToken);

        /// <inheritdoc />
        public Task DeactivateAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Assembly? GetAssembly(string pluginId) => null;

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetAssemblies() => [];

        /// <inheritdoc />
        public object? GetPlugin(string pluginId) => null;

        /// <inheritdoc />
        public bool IsQuarantined(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId) => null;
    }
}
