// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 待清理目录长期被占用时的探测预算测试
/// </summary>
/// <remarks>
/// 清扫失败只在前两次触发回收探测，之后只重试删除，长期占用不会让每个周期停顿全进程。
/// </remarks>
public sealed class FurionPendingCleanupProbeBudgetTests
{
    /// <summary>
    /// 验证连续五个失败清扫最多触发两次探测
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_PersistentlyFailingCleanup_ProbesAtMostThree(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(storage: new ThrowingStorage());
        context.Ledger.RegisterCleanup("demo");
        FurionPluginUnloadCollection.ResetProbeCallCount();

        for (var sweep = 0; sweep < 5; sweep++)
        {
            await context.Registry.SweepPendingCleanupAsync(cancellationToken);
        }

        await Assert.That(FurionPluginUnloadCollection.ProbeCallCount <= 3).IsTrue().Because($"probe count was {FurionPluginUnloadCollection.ProbeCallCount}; a persistently locked cleanup must not force a collection every sweep.");
        await Assert.That(context.Ledger.GetCleanups()).IsEquivalentTo(["demo"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证仅存在待重启行时清扫不做额外回收探测
    /// </summary>
    /// <remarks>
    /// 被 EF/SQLite 钉住的插件会长期保留 unload 待重启行，
    /// 每轮清扫都强制一次探测会把周期清扫变成周期停顿，一次探测含两次阻塞全量 GC 与最多 5 秒终结器等待。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_UnloadPendingRestartOnly_DoesNotProbe(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        FurionPluginUnloadCollection.ResetProbeCallCount();

        for (var sweep = 0; sweep < 3; sweep++)
        {
            context.Ledger.RegisterRestart("pinned", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
            await context.Registry.SweepPendingCleanupAsync(cancellationToken);
        }

        await Assert.That(FurionPluginUnloadCollection.ProbeCallCount).IsEqualTo(0)
            .Because("A pinned load context keeps its pending-restart row for a long time; the cleanup sweep must not force a collection on every pass just because the row exists.");
        await Assert.That(context.Ledger.GetRestarts()).IsEmpty();
    }

    /// <summary>
    /// 验证启动清扫无法枚举插件目录时启动失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_StartupSweepCannotEnumerate_FailsStartup(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(storage: new ThrowingStorage { ThrowOnSweep = true });

        _ = await Assert.That(async () => await context.Registry.SweepPendingCleanupAsync(cancellationToken)).ThrowsExactly<IOException>();
    }

    /// <summary>
    /// 验证周期清扫无法枚举插件目录时记录警告并继续
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_PeriodicSweepCannotEnumerate_Continues(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(storage: new ThrowingStorage { ThrowOnSweep = true });

        await context.Registry.SweepPendingCleanupPeriodicAsync(cancellationToken);
    }

    /// <summary>
    /// 删除总是失败的插件文件存储
    /// </summary>
    private sealed class ThrowingStorage : IFurionPluginStorage
    {
        /// <summary>
        /// 是否让残留清扫失败
        /// </summary>
        public bool ThrowOnSweep { get; init; }

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => Path.Combine(Path.GetTempPath(), pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => Path.Combine(Path.GetTempPath(), ".pending-upgrade", pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) =>
            Task.FromException(new IOException($"The plugin directory '{pluginId}' is locked."));

        /// <inheritdoc />
        public string? Backup(string pluginId) => null;

        /// <inheritdoc />
        public void RestoreBackup(string pluginId, string? backupId)
        {
        }

        /// <inheritdoc />
        public void DiscardBackup(string? backupId)
        {
        }

        /// <inheritdoc />
        public void HoldInstalledForPendingUpgrade(string pluginId)
        {
        }

        /// <inheritdoc />
        public string? ApplyPendingUpgrade(string pluginId) => null;

        /// <inheritdoc />
        public void DiscardPendingUpgrade(string pluginId)
        {
        }

        /// <inheritdoc />
        public bool PendingUpgradeExists(string pluginId) => false;

        /// <inheritdoc />
        public FurionStorageSweepResult SweepUpgradeResidue(IReadOnlySet<string> retainedUpgradePluginIds, IReadOnlyDictionary<string, string>? installedVersions = null, Action<string>? onPreservedBackup = null) =>
            ThrowOnSweep
                ? throw new IOException("The plugin directory could not be enumerated.")
                : new(0, 0);
    }
}
