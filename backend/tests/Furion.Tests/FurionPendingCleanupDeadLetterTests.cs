// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 待清理残留到达重试上界后放弃的测试
/// </summary>
/// <remarks>
/// 删除连续失败达到上界后进入放弃状态。
/// 停止重试并发布一次放弃事件。
/// </remarks>
public sealed class FurionPendingCleanupDeadLetterTests
{
    /// <summary>
    /// 验证连续失败达到上界后进入放弃、发布一次放弃事件，且后续清扫不再尝试删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_RepeatedFailure_AbandonsAfterMaxAttemptsAndStopsRetrying(CancellationToken cancellationToken)
    {
        var tempDirectory = TestHelpers.CreateTempDirectory();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                MaxCleanupAttempts = 2,
            },
        };
        var environment = new TestHelpers.FakeEnvironment(tempDirectory);
        var failing = new FailingDeleteStorage(new FurionFileSystemPluginStorage(options, environment));
        using var testContext = new RegistryTestContext(options, storage: failing, tempDirectory: tempDirectory);

        var abandoned = new List<FurionPluginCleanupAbandonedEvent>();
        testContext.Bus.Subscribe<FurionPluginCleanupAbandonedEvent>((@event, _) =>
        {
            lock (abandoned)
            {
                abandoned.Add(@event);
            }

            return Task.CompletedTask;
        }, FurionDefaults.BrainId);

        testContext.Ledger.RegisterCleanup("ghost");
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.SweepPendingCleanupAsync(cancellationToken);
        await Assert.That(failing.DeleteCalls).IsEqualTo(1);
        await Assert.That(abandoned).IsEmpty();
        await Assert.That(testContext.Registry.PendingCleanup).Contains("ghost");

        await lifecycle.SweepPendingCleanupAsync(cancellationToken);
        await Assert.That(failing.DeleteCalls).IsEqualTo(2);
        var @event = (await Assert.That(abandoned).HasSingleItem())!;
        await Assert.That(@event.PluginId).IsEqualTo("ghost");
        await Assert.That(@event.Attempts).IsEqualTo(2);
        await Assert.That(testContext.Registry.PendingCleanup).DoesNotContain("ghost");
        await Assert.That((await Assert.That(testContext.Ledger.GetAbandonedCleanups()).HasSingleItem())!).IsEqualTo(("ghost", 2));
        var deadLetter = (await Assert.That(testContext.Registry.AbandonedCleanups).HasSingleItem())!;
        await Assert.That(deadLetter.PluginId).IsEqualTo("ghost");
        await Assert.That(deadLetter.Attempts).IsEqualTo(2);
        IFurionPluginAdministration administration = new FurionPluginAdministration(testContext.Registry);
        await Assert.That((await Assert.That(administration.AbandonedCleanups).HasSingleItem())!.PluginId).IsEqualTo("ghost");

        await lifecycle.SweepPendingCleanupAsync(cancellationToken);
        await Assert.That(failing.DeleteCalls).IsEqualTo(2);
    }

    /// <summary>
    /// 验证删除成功即撤销待清理条目，不计数、不进入放弃
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_SuccessfulDelete_RemovesEntryWithoutAbandon(CancellationToken cancellationToken)
    {
        var tempDirectory = TestHelpers.CreateTempDirectory();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                MaxCleanupAttempts = 2,
            },
        };
        var environment = new TestHelpers.FakeEnvironment(tempDirectory);
        using var testContext = new RegistryTestContext(options, storage: new FurionFileSystemPluginStorage(options, environment), tempDirectory: tempDirectory);

        testContext.Ledger.RegisterCleanup("never-existed");
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(testContext.Registry.PendingCleanup).DoesNotContain("never-existed");
        await Assert.That(testContext.Ledger.GetAbandonedCleanups()).IsEmpty();
        await Assert.That(testContext.Registry.AbandonedCleanups).IsEmpty();
    }

    /// <summary>
    /// 删除始终失败的插件文件存储假件
    /// </summary>
    /// <remarks>
    /// 包装真实文件存储，删除插件目录时计数并抛 IOException。
    /// 模拟目录被其他进程占用，验证删除失败的残留进入死信记录。
    /// </remarks>
    private sealed class FailingDeleteStorage : IFurionPluginStorage
    {
        /// <summary>
        /// 被包装的真实存储
        /// </summary>
        private readonly IFurionPluginStorage _inner;

        /// <summary>
        /// 初始化失败存储包装
        /// </summary>
        /// <param name="inner">被包装的真实存储</param>
        public FailingDeleteStorage(IFurionPluginStorage inner) => _inner = inner;

        /// <summary>
        /// 删除被调用次数
        /// </summary>
        public int DeleteCalls { get; private set; }

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => _inner.GetInstallPath(pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => _inner.GetPendingUpgradePath(pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => _inner.StageAsync(pluginId, package, cancellationToken);

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            DeleteCalls++;
            throw new IOException("The plugin directory is locked by another process.");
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
}
