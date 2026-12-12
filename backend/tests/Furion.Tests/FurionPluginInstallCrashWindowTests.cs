// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 升级过程中进程崩溃窗口的恢复测试
/// </summary>
/// <remarks>
/// 升级过程包含备份旧目录、写入新目录与替换记录等多步操作。
/// 进程在中间被强杀时启动清扫不能把唯一的旧版本备份当残留删掉。
/// </remarks>
public sealed class FurionPluginInstallCrashWindowTests
{
    /// <summary>
    /// 验证完整性已写入而记录未保存时启动对账按安装目录版本写回记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CrashBetweenIntegrityAndRecord_ReconcilesOrRestores(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var environment = new TestHelpers.FakeEnvironment(context.TempDirectory);
        const string pluginId = "crash-reconcile";
        var installPath = context.Storage.GetInstallPath(pluginId);
        Directory.CreateDirectory(installPath);
        var installed = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "2.0.0",
            Entry = pluginId + ".dll"
        };
        File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(installed));
        File.WriteAllText(Path.Combine(installPath, pluginId + ".dll"), "new-entry");
        await FurionPackageIntegrity.WriteFromDirectoryAsync(installPath, pluginId, context.Options, environment, cancellationToken);
        await context.Store.SaveAsync(CreateRecord(pluginId, "1.0.0") with { InstallPath = installPath }, cancellationToken);

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        var record = (await context.Store.LoadAsync(cancellationToken)).Single(candidate => candidate.PluginId == pluginId);
        await Assert.That(record.Manifest.Version).IsEqualTo("2.0.0")
            .Because("the installed directory passed integrity verification and is the version the record must describe.");
        await Assert.That(context.Ledger.GetRestarts()).Contains(restart => restart.PluginId == pluginId && restart.Reason == FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That(Directory.Exists(installPath)).IsTrue();
    }

    /// <summary>
    /// 验证记录已删而升级操作已登记时启动恢复旧版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeCrashAfterRecordDeleteBeforeOperation_RestoresPreviousVersion(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var environment = new TestHelpers.FakeEnvironment(context.TempDirectory);
        const string pluginId = "crash-upgrade-restore";
        var installPath = context.Storage.GetInstallPath(pluginId);
        Directory.CreateDirectory(installPath);
        var installed = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Entry = pluginId + ".dll"
        };
        File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(installed));
        File.WriteAllText(Path.Combine(installPath, pluginId + ".dll"), "old-entry");
        await FurionPackageIntegrity.WriteFromDirectoryAsync(installPath, pluginId, context.Options, environment, cancellationToken);
        await context.Store.SaveAsync(CreateRecord(pluginId, "1.0.0") with { InstallPath = installPath }, cancellationToken);

        var backupId = context.Storage.Backup(pluginId);
        await Assert.That(backupId).IsNotNull();
        context.Ledger.RegisterOperation(pluginId, "upgrade", "2.0.0", backupId);
        await context.Store.DeleteAsync(pluginId, cancellationToken);

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        var record = (await context.Store.LoadAsync(cancellationToken)).SingleOrDefault(candidate => candidate.PluginId == pluginId);
        await Assert.That(record).IsNotNull()
            .Because("an upgrade operation registered before the record was deleted must let startup restore the previous version");
        await Assert.That(record!.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await Assert.That(context.Ledger.GetRestarts()).Contains(restart => restart.PluginId == pluginId && restart.Reason == FurionDefaults.PendingRestartReasonUpgrade);
    }

    /// <summary>
    /// 验证记录缺失时保留升级备份
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterBackupWithoutRecord_KeepsBackupForRecovery(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        var backup = CreateBackup(context, "crash-missing", "2.0.0");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue()
            .Because("the only copy of the previous version must survive the sweep when no record explains it.");
    }

    /// <summary>
    /// 验证记录版本与备份版本不一致时保留备份
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterBackupWithOlderRecord_KeepsBackupForRecovery(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-stale", "1.0.0"), cancellationToken);
        var backup = CreateBackup(context, "crash-stale", "2.0.0");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue()
            .Because("a backup of a newer version than the surviving record belongs to an interrupted upgrade.");
    }

    /// <summary>
    /// 验证备份版本与记录一致时按残留清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterBackupWithMatchingRecord_DeletesStaleBackup(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-clean", "1.0.0"), cancellationToken);
        var backup = CreateBackup(context, "crash-clean", "1.0.0");
        CreateInstalledCopy(context, "crash-clean", "1.0.0");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsFalse()
            .Because("a backup matching the installed version is a finished upgrade leftover.");
    }

    /// <summary>
    /// 验证安装目录缺失时版本匹配的备份被保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterBackupWithoutBackupIdIntent_KeepsBackupForRecovery(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-nointent", "1.0.0"), cancellationToken);
        var backup = CreateBackup(context, "crash-nointent", "1.0.0");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue()
            .Because("a version-matching backup is the only copy when the install directory disappeared in the crash window.");
    }

    /// <summary>
    /// 验证安装目录缺失时版本匹配的备份不因重复清扫被删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterBackupWithMatchingRecordAndMissingInstall_KeepsBackupForRecovery(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-nopayload", "1.0.0"), cancellationToken);
        var backup = CreateBackup(context, "crash-nopayload", "1.0.0");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);
        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue()
            .Because("the second sweep must not delete the only remaining copy of a missing install directory.");
    }

    /// <summary>
    /// 验证升级意图缺备份标识且安装目录缺失时用备份恢复
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reconcile_UpgradeIntentWithoutBackupIdAndMissingInstall_RestoresPreviousCopy(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-restore", "1.0.0"), cancellationToken);
        var backup = CreateBackup(context, "crash-restore", "1.0.0");
        context.Ledger.RegisterOperation("crash-restore", "upgrade", "2.0.0");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        var installPath = context.Storage.GetInstallPath("crash-restore");
        await Assert.That(File.Exists(Path.Combine(installPath, FurionDefaults.ManifestFileName))).IsTrue()
            .Because("an interrupted upgrade whose install directory vanished must be rolled back to the backup copy.");
        await Assert.That(Directory.Exists(backup)).IsFalse()
            .Because("the restored backup is moved back into the install directory.");
    }

    /// <summary>
    /// 验证升级意图保留版本匹配的备份
    /// </summary>
    /// <remarks>
    /// 备份版本与记录一致时默认按残留清理。
    /// 只有升级意图能证明升级未完成。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterInterruptedUpgradeIntent_KeepsMatchingBackup(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-intent", "1.0.0"), cancellationToken);
        var backup = CreateBackup(context, "crash-intent", "1.0.0");
        context.Ledger.RegisterOperation("crash-intent", "upgrade", "2.0.0", backupId: Path.GetFileName(backup));

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue()
            .Because("an interrupted upgrade intent must keep the backup even when its version temporarily matches the record.");
    }

    /// <summary>
    /// 验证周期清扫对保留备份只告警一次
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepPendingCleanupPeriodic_RepeatedPreserve_LogsWarningOnce(CancellationToken cancellationToken)
    {
        var logger = new RegistryRecordingLogger();
        using var context = CreateContext(logger);
        var backup = CreateBackup(context, "crash-unrecorded", "2.0.0");

        await context.Registry.SweepPendingCleanupPeriodicAsync(cancellationToken);
        await context.Registry.SweepPendingCleanupPeriodicAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue();
        await Assert.That(logger.Entries).HasSingleItem(entry => entry.Message.Contains("Kept upgrade backup", StringComparison.Ordinal));
        await Assert.That(logger.Entries).DoesNotContain(entry => entry.Level is LogLevel.Warning && entry.Message.Contains("Plugin residue sweep finished", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证清单缺失且记录存在的备份残片会被清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterPartiallyDeletedBackupWithMatchingRecord_FinishesDeletion(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-partial", "1.0.0"), cancellationToken);
        var backup = Path.Combine(
            context.TempDirectory,
            context.Options.PluginHost.InstallDirectory,
            ".backup",
            "crash-partial." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, "crash-partial.dll"), "backup-entry");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsFalse()
            .Because("a partially deleted backup whose plugin is still installed must not be preserved forever.");
        var pluginRoot = Path.Combine(context.TempDirectory, context.Options.PluginHost.InstallDirectory);
        await Assert.That(Directory.Exists(Path.Combine(pluginRoot, ".backup"))).IsFalse();
    }

    /// <summary>
    /// 验证清单读不出时仍按恢复材料保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepAfterUnreadableBackupManifest_KeepsBackupForRecovery(CancellationToken cancellationToken)
    {
        using var context = CreateContext();
        await context.Store.SaveAsync(CreateRecord("crash-unreadable", "1.0.0"), cancellationToken);
        var backup = Path.Combine(
            context.TempDirectory,
            context.Options.PluginHost.InstallDirectory,
            ".backup",
            "crash-unreadable." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, FurionDefaults.ManifestFileName), "{");
        File.WriteAllText(Path.Combine(backup, "crash-unreadable.dll"), "backup-entry");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(backup)).IsTrue()
            .Because("a backup whose manifest cannot be parsed may still be the only recoverable copy.");
    }

    /// <summary>
    /// 创建崩溃窗口测试上下文
    /// </summary>
    /// <param name="logger">注册中心日志记录器，默认空表示不记录</param>
    /// <returns>测试上下文</returns>
    private static RegistryTestContext CreateContext(ILogger<FurionPluginRegistry>? logger = null)
    {
        var root = TestHelpers.CreateTempDirectory();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
        };
        var environment = new TestHelpers.FakeEnvironment(root);
        return new RegistryTestContext(
            options: options,
            storage: new FurionFileSystemPluginStorage(options, environment),
            store: new FurionInMemoryPluginStore(),
            tempDirectory: root,
            logger: logger);
    }

    /// <summary>
    /// 在安装根下构造一个升级备份目录
    /// </summary>
    /// <param name="context">测试上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">备份里的清单版本</param>
    /// <returns>备份目录绝对路径</returns>
    private static string CreateBackup(RegistryTestContext context, string pluginId, string version)
    {
        var backup = Path.Combine(
            context.TempDirectory,
            context.Options.PluginHost.InstallDirectory,
            ".backup",
            pluginId + "." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = version,
            Entry = pluginId + ".dll"
        };
        File.WriteAllText(Path.Combine(backup, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(backup, pluginId + ".dll"), "backup-entry");
        return backup;
    }

    /// <summary>
    /// 在安装根下构造已安装副本
    /// </summary>
    /// <param name="context">测试上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">安装清单版本</param>
    /// <returns>安装目录绝对路径</returns>
    private static string CreateInstalledCopy(RegistryTestContext context, string pluginId, string version)
    {
        var installPath = context.Storage.GetInstallPath(pluginId);
        Directory.CreateDirectory(installPath);
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = version,
            Entry = pluginId + ".dll"
        };
        File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(installPath, pluginId + ".dll"), "installed-entry");
        return installPath;
    }

    /// <summary>
    /// 构造已安装记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string pluginId, string version) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = version, Entry = pluginId + ".dll" },
        State = FurionPluginState.Enabled,
        InstallPath = Path.Combine("install", pluginId),
        InstalledAtUtc = DateTimeOffset.UnixEpoch,
        Entry = pluginId + ".dll"
    };

    /// <summary>
    /// 收集注册中心全部日志的假日志记录器
    /// </summary>
    private sealed class RegistryRecordingLogger : ILogger<FurionPluginRegistry>
    {
        /// <summary>
        /// 已记录的级别与消息
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
