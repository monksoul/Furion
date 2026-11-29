// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 延后清理与重装交叉路径测试
/// </summary>
/// <remarks>
/// 记录删除失败会登记 removeRecord 清理条目。
/// 重装之后该条目必须被撤销，不能删除新装的记录与目录。
/// </remarks>
public sealed class FurionDeferredCleanupReinstallTests
{
    /// <summary>
    /// 验证重装后旧清理条目不再删除新记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="Exception">存在平台专属行为时抛出</exception>
    [Test]
    public async Task RemoveRecordCleanup_DoesNotDeleteReinstalledPlugin(CancellationToken cancellationToken)
    {
        var store = new FailOnceRecordDeleteStore();
        using var context = new RegistryTestContext(store: store);
        const string pluginId = "acme-deferred";
        _ = await context.InstallAsync(
            TestHelpers.Manifest(pluginId),
            new FurionInstallOptions { ActivateAfterInstall = false },
            cancellationToken);

        store.FailNextDelete = true;
        _ = await context.Registry.UninstallAsync(
            pluginId,
            new FurionUninstallOptions { RemoveData = false },
            cancellationToken);

        var cleanups = context.Ledger.GetCleanupEntries();
        await Assert.That(cleanups).HasSingleItem();
        await Assert.That(cleanups[0].PluginId).IsEqualTo(pluginId);
        await Assert.That(cleanups[0].RemoveRecord).IsTrue();

        _ = await context.InstallAsync(
            TestHelpers.Manifest(pluginId),
            new FurionInstallOptions { ActivateAfterInstall = false, ReplaceExisting = true },
            cancellationToken);

        await Assert.That(context.Ledger.GetCleanupEntries()).IsEmpty()
            .Because("a successful install must revoke the stale cleanup entry before the next sweep.");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        var records = await context.Store.LoadAsync(cancellationToken);
        await Assert.That(records.Any(record => record.PluginId == pluginId)).IsTrue()
            .Because("a reinstalled plugin must keep its record after the deferred cleanup sweep.");
        await Assert.That(context.Ledger.GetCleanupEntries()).IsEmpty()
            .Because("the successful reinstall must clear the stale cleanup entry.");
    }

    /// <summary>
    /// 验证清扫遇到重装后重新登记的旧条目时按重装跳过
    /// </summary>
    /// <remarks>
    /// 模拟安装已写出记录、但撤销条目之前进程崩溃的窗口。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepCleanup_RegisteredBeforeReinstall_IsSkipped(CancellationToken cancellationToken)
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow.AddDays(-1));
        var ledger = new FurionPendingLedger(
            new FurionOptions(),
            new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()),
            NullLogger<FurionPendingLedger>.Instance,
            clock);
        using var context = new RegistryTestContext(ledger: ledger);
        const string pluginId = "acme-crash-window";
        _ = await context.InstallAsync(
            TestHelpers.Manifest(pluginId),
            new FurionInstallOptions { ActivateAfterInstall = false },
            cancellationToken);

        context.Ledger.RegisterCleanup(pluginId, removeData: false, removeRecord: true);

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        var records = await context.Store.LoadAsync(cancellationToken);
        await Assert.That(records.Any(record => record.PluginId == pluginId)).IsTrue()
            .Because("a record installed after the cleanup registration must not be deleted by the sweep.");
        await Assert.That(context.Ledger.GetCleanupEntries()).IsEmpty();
    }

    /// <summary>
    /// 可手动拨动的测试时钟
    /// </summary>
    /// <param name="utcNow">初始 UTC 时刻</param>
    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        /// <summary>
        /// 当前 UTC 时刻
        /// </summary>
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    /// <summary>
    /// 首次删除记录抛错、之后正常的记录存储
    /// </summary>
    private sealed class FailOnceRecordDeleteStore : IFurionPluginStore
    {
        /// <summary>
        /// 内层进程内记录存储
        /// </summary>
        private readonly FurionInMemoryPluginStore _inner = new();

        /// <summary>
        /// 下一次删除是否失败
        /// </summary>
        public bool FailNextDelete { get; set; }

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken) =>
            _inner.LoadAsync(cancellationToken);

        /// <inheritdoc />
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken) =>
            _inner.SaveAsync(record, cancellationToken);

        /// <inheritdoc />
        /// <exception cref="IOException">被要求失败时抛出</exception>
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            if (FailNextDelete)
            {
                FailNextDelete = false;
                throw new IOException("probe: record delete failed once.");
            }

            return _inner.DeleteAsync(pluginId, cancellationToken);
        }
    }
}
