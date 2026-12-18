// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;
using System.Collections.Frozen;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 文件系统插件文件存储的测试
/// </summary>
/// <remarks>
/// 覆盖安装目录拼接、解包落地、备份恢复与残留清扫。
/// 解包失败不留下半成品，替换失败保留替换前的版本。
/// 用例各自使用临时目录，释放时删掉。
/// </remarks>
public sealed class FurionFileSystemPluginStorageTests : IDisposable
{
    /// <summary>
    /// 验证越界写法的备份标识被拒绝
    /// </summary>
    /// <param name="backupId">备份标识</param>
    [Test]
    [Arguments("C:evil")]
    [Arguments("../evil")]
    [Arguments("a/b")]
    public async Task BackupId_EscapingForm_IsRejected(string backupId)
    {
        var storage = CreateStorage();

        var exception = (await Assert.That(() =>
        {
            storage.DiscardBackup(backupId);
            return true;
        }).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("backupId");
    }

    /// <summary>
    /// 临时目录
    /// </summary>
    private readonly string _tempDirectory = TestHelpers.CreateTempDirectory();

    /// <summary>
    /// 构建文件系统插件存储
    /// </summary>
    /// <param name="options">存储选项，默认空</param>
    /// <returns>插件文件存储</returns>
    private FurionFileSystemPluginStorage CreateStorage(FurionOptions? options = null) => new(options ?? new FurionOptions(), new TestHelpers.FakeEnvironment(_tempDirectory));

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_tempDirectory);

    /// <summary>
    /// 验证备份文件短暂被占用时丢弃重试成功
    /// </summary>
    /// <remarks>
    /// 卸载后文件可能被短暂占用，删除按重试处理。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DiscardBackup_FileTransientlyLocked_RetriesAndSucceeds(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();
        var installPath = storage.GetInstallPath("demo");
        Directory.CreateDirectory(installPath);
        var entryPath = Path.Combine(installPath, "Furion.Sandbox.dll");
        File.WriteAllText(entryPath, "payload");

        var backupId = storage.Backup("demo");
        await Assert.That(backupId).IsNotNull();

        var backupRoot = Path.Combine(Path.GetDirectoryName(installPath)!, ".backup");
        var backupPath = Path.Combine(backupRoot, backupId!);
        await Assert.That(Directory.Exists(backupPath)).IsTrue();

        var handle = new FileStream(Path.Combine(backupPath, "Furion.Sandbox.dll"), FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () =>
        {
            await Task.Delay(150, cancellationToken);
            handle.Dispose();
        }, cancellationToken);

        storage.DiscardBackup(backupId);
        await release;

        await Assert.That(Directory.Exists(backupPath)).IsFalse();
        await Assert.That(Directory.Exists(backupRoot)).IsFalse();
    }

    /// <summary>
    /// 验证空构造参数抛出参数空异常
    /// </summary>
    [Test]
    public async Task Constructor_NullArguments_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionFileSystemPluginStorage(null!, new TestHelpers.FakeEnvironment(_tempDirectory))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");
        var exception2 = (await Assert.That(() => new FurionFileSystemPluginStorage(new FurionOptions(), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("environment");
    }

    /// <summary>
    /// 验证安装目录拼接
    /// </summary>
    [Test]
    public async Task GetInstallPath_ValidId_CombinesRootAndPluginId()
    {
        var storage = CreateStorage();

        var path = storage.GetInstallPath("demo");

        await Assert.That(path).IsEqualTo(Path.Combine(_tempDirectory, "furion-plugins", "demo"));
    }

    /// <summary>
    /// 验证非法插件标识抛出参数异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    [Test]
    [Arguments(" ")]
    [Arguments("Bad")]
    public async Task GetInstallPath_InvalidId_ThrowsArgumentException(string pluginId)
    {
        var exception = (await Assert.That(() => CreateStorage().GetInstallPath(pluginId)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证无备份目录时清扫返回零
    /// </summary>
    [Test]
    public async Task SweepResidue_WithoutBackupRoot_ReturnsZero()
    {
        var sweep = CreateStorage().SweepUpgradeResidue(FrozenSet<string>.Empty);

        await Assert.That(sweep.Swept).IsEqualTo(0);
        await Assert.That(sweep.Skipped).IsEqualTo(0);
    }

    /// <summary>
    /// 验证空备份根目录在清扫时也会被删除
    /// </summary>
    [Test]
    public async Task SweepResidue_EmptyBackupRoot_RemovesRoot()
    {
        var storage = CreateStorage();
        var backupRoot = Path.Combine(_tempDirectory, "furion-plugins", ".backup");
        Directory.CreateDirectory(backupRoot);

        var sweep = storage.SweepUpgradeResidue(FrozenSet<string>.Empty);

        await Assert.That(sweep.Swept).IsEqualTo(0);
        await Assert.That(sweep.Skipped).IsEqualTo(0);
        await Assert.That(Directory.Exists(backupRoot)).IsFalse();
    }

    /// <summary>
    /// 验证清扫备份目录并删除空备份根目录
    /// </summary>
    [Test]
    public async Task SweepResidue_SweepsBackupsAndRemovesEmptyRoot()
    {
        var storage = CreateStorage();
        var backupRoot = Path.Combine(_tempDirectory, "furion-plugins", ".backup");
        Directory.CreateDirectory(Path.Combine(backupRoot, "one"));
        Directory.CreateDirectory(Path.Combine(backupRoot, "two"));
        File.WriteAllText(Path.Combine(backupRoot, "one", "a.txt"), "1");

        var sweep = storage.SweepUpgradeResidue(FrozenSet<string>.Empty);

        await Assert.That(sweep.Swept).IsEqualTo(2);
        await Assert.That(sweep.Skipped).IsEqualTo(0);
        await Assert.That(Directory.Exists(backupRoot)).IsFalse();
    }

    /// <summary>
    /// 验证待升级插件备份保留而其余被清扫
    /// </summary>
    [Test]
    public async Task SweepUpgradeResidue_WithRetainedUpgrade_KeepsOnlyThatPluginsBackup()
    {
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        var pendingRoot = Path.Combine(root, ".pending-upgrade");
        Directory.CreateDirectory(Path.Combine(pendingRoot, "kept"));
        Directory.CreateDirectory(Path.Combine(pendingRoot, "orphan"));
        var backupRoot = Path.Combine(root, ".backup");
        var keptBackup = Path.Combine(backupRoot, "kept." + Guid.NewGuid().ToString("N"));
        var orphanBackup = Path.Combine(backupRoot, "orphan." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(keptBackup);
        Directory.CreateDirectory(orphanBackup);

        var sweep = storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal) { "kept" });

        await Assert.That(Directory.Exists(Path.Combine(pendingRoot, "kept"))).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(pendingRoot, "orphan"))).IsFalse();
        await Assert.That(Directory.Exists(keptBackup)).IsTrue();
        await Assert.That(Directory.Exists(orphanBackup)).IsFalse();
        await Assert.That(sweep.Swept).IsEqualTo(2);
        await Assert.That(sweep.Skipped).IsEqualTo(0);
    }

    /// <summary>
    /// 在备份根下构造带清单的升级备份
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">备份清单版本</param>
    /// <returns>备份目录绝对路径</returns>
    private string CreateUpgradeBackup(string pluginId, string version)
    {
        var directory = Path.Combine(_tempDirectory, "furion-plugins", ".backup", pluginId + "." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = version,
            Entry = pluginId + ".dll"
        };
        File.WriteAllText(Path.Combine(directory, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        return directory;
    }

    /// <summary>
    /// 验证同一份保留备份重复清扫时只通知一次
    /// </summary>
    [Test]
    public async Task SweepUpgradeResidue_RepeatedPreserve_NotifiesOnce()
    {
        var storage = CreateStorage();
        var backup = CreateUpgradeBackup("demo", "2.0.0");
        var installedVersions = new Dictionary<string, string>(StringComparer.Ordinal) { ["demo"] = "1.0.0" };
        var notified = new List<string>();

        var first = storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal), installedVersions, notified.Add);
        var second = storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal), installedVersions, notified.Add);

        await Assert.That(Directory.Exists(backup)).IsTrue();
        await Assert.That(first.Preserved).IsEqualTo(1);
        await Assert.That(second.Preserved).IsEqualTo(1);
        await Assert.That(notified).HasSingleItem();
        await Assert.That(first.Skipped).IsEqualTo(0);
        await Assert.That(second.Skipped).IsEqualTo(0);
    }

    /// <summary>
    /// 验证无待应用升级时清扫全部副本与备份
    /// </summary>
    [Test]
    public async Task SweepUpgradeResidue_WithoutRetainedUpgrade_SweepsPendingAndBackups()
    {
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        var pendingRoot = Path.Combine(root, ".pending-upgrade");
        Directory.CreateDirectory(Path.Combine(pendingRoot, "orphan"));
        var backupRoot = Path.Combine(root, ".backup");
        Directory.CreateDirectory(Path.Combine(backupRoot, "old"));

        var sweep = storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal));

        await Assert.That(Directory.Exists(Path.Combine(pendingRoot, "orphan"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(backupRoot, "old"))).IsFalse();
        await Assert.That(sweep.Swept).IsEqualTo(2);
        await Assert.That(sweep.Skipped).IsEqualTo(0);
    }

    /// <summary>
    /// 验证被占用备份先清可删文件后由下次清扫删完
    /// </summary>
    /// <remarks>
    /// 目录里只留被映射的入口文件，不保留整份备份。
    /// </remarks>
    [Test]
    public async Task SweepUpgradeResidue_LockedMatchingBackup_PurgesUnlockedFilesAndRetries()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Only Windows locks a mapped assembly against deletion.");
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        var backupRoot = Path.Combine(root, ".backup");
        var backup = Path.Combine(backupRoot, "demo." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll" };
        File.WriteAllText(Path.Combine(backup, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(backup, "leftover.txt"), "x");
        var entry = Path.Combine(backup, "demo.dll");
        File.WriteAllText(entry, "x");
        var versions = new Dictionary<string, string>(StringComparer.Ordinal) { ["demo"] = "1.0.0" };
        var installPath = Path.Combine(root, "demo");
        Directory.CreateDirectory(installPath);
        File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(installPath, "demo.dll"), "x");

        using (File.Open(entry, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var sweep = storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal), versions);
            await Assert.That(sweep.Skipped).IsEqualTo(1);
            await Assert.That(Directory.Exists(backup)).IsTrue();
            await Assert.That(File.Exists(Path.Combine(backup, FurionDefaults.ManifestFileName))).IsFalse();
            await Assert.That(File.Exists(Path.Combine(backup, "leftover.txt"))).IsFalse();
            await Assert.That(Directory.GetFiles(backup)).IsEquivalentTo([entry], CollectionOrdering.Matching);
        }

        var retry = storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal), versions);
        await Assert.That(retry.Swept).IsEqualTo(1);
        await Assert.That(Directory.Exists(backup)).IsFalse();
    }

    /// <summary>
    /// 验证恢复备份拒绝越界备份标识
    /// </summary>
    [Test]
    public async Task RestoreBackup_TraversalBackupId_Rejected()
    {
        var storage = CreateStorage();

        await Assert.That(() => storage.RestoreBackup("demo", "../escape")).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证丢弃备份拒绝越界备份标识
    /// </summary>
    [Test]
    public async Task DiscardBackup_TraversalBackupId_Rejected()
    {
        var storage = CreateStorage();

        await Assert.That(() => storage.DiscardBackup("../escape")).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证提交标记驱动的清扫不依赖备份清单版本
    /// </summary>
    [Test]
    public async Task SweepCommittedBackups_MismatchedManifest_PurgesBackupAndMarker()
    {
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        var backupRoot = Path.Combine(root, ".backup");
        var backupId = "demo." + Guid.NewGuid().ToString("N");
        var backup = Path.Combine(backupRoot, backupId);
        Directory.CreateDirectory(backup);
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "9.9.9", Entry = "demo.dll" };
        File.WriteAllText(Path.Combine(backup, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(backup, "demo.dll"), "x");
        storage.MarkBackupCommitted(backupId);
        var marker = Path.Combine(backupRoot, backupId + ".committed");
        await Assert.That(File.Exists(marker)).IsTrue();

        var sweep = storage.SweepCommittedBackups();

        await Assert.That(sweep.Swept).IsEqualTo(1);
        await Assert.That(Directory.Exists(backup)).IsFalse();
        await Assert.That(File.Exists(marker)).IsFalse();
    }

    /// <summary>
    /// 验证备份已不存在时只清理提交标记
    /// </summary>
    [Test]
    public async Task SweepCommittedBackups_OrphanMarker_RemovesMarker()
    {
        var storage = CreateStorage();
        var backupRoot = Path.Combine(_tempDirectory, "furion-plugins", ".backup");
        Directory.CreateDirectory(backupRoot);
        var marker = Path.Combine(backupRoot, "demo.missing.committed");
        File.WriteAllText(marker, string.Empty);

        _ = storage.SweepCommittedBackups();

        await Assert.That(File.Exists(marker)).IsFalse();
        await Assert.That(Directory.Exists(backupRoot)).IsFalse();
    }

    /// <summary>
    /// 验证备份被占用时只留入口文件与标记
    /// </summary>
    /// <remarks>
    /// 下一次清扫释放后删除剩余文件与标记。
    /// </remarks>
    [Test]
    public async Task SweepCommittedBackups_LockedEntry_LeavesEntryAndMarker()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Only Windows locks a mapped assembly against deletion.");
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        var backupRoot = Path.Combine(root, ".backup");
        var backupId = "demo." + Guid.NewGuid().ToString("N");
        var backup = Path.Combine(backupRoot, backupId);
        Directory.CreateDirectory(backup);
        File.WriteAllText(Path.Combine(backup, FurionDefaults.ManifestFileName), "{}");
        File.WriteAllText(Path.Combine(backup, "leftover.txt"), "x");
        var entry = Path.Combine(backup, "demo.dll");
        File.WriteAllText(entry, "x");
        storage.MarkBackupCommitted(backupId);
        var marker = Path.Combine(backupRoot, backupId + ".committed");

        using (File.Open(entry, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var sweep = storage.SweepCommittedBackups();
            await Assert.That(sweep.Skipped).IsEqualTo(1);
            await Assert.That(File.Exists(marker)).IsTrue();
            await Assert.That(Directory.GetFiles(backup)).IsEquivalentTo([entry], CollectionOrdering.Matching);
        }

        var retry = storage.SweepCommittedBackups();
        await Assert.That(retry.Swept).IsEqualTo(1);
        await Assert.That(Directory.Exists(backup)).IsFalse();
        await Assert.That(File.Exists(marker)).IsFalse();
    }

    /// <summary>
    /// 验证无清单孤儿目录被观测计数且不删除
    /// </summary>
    [Test]
    public async Task SweepOrphanInstalls_DirectoryWithoutManifest_CountsUnmanifested()
    {
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        var orphan = Path.Combine(root, "ghost");
        Directory.CreateDirectory(orphan);
        await File.WriteAllTextAsync(Path.Combine(orphan, "demo.dll"), "x");

        var sweep = storage.SweepOrphanInstalls(new HashSet<string>(StringComparer.Ordinal));

        await Assert.That(sweep.Unmanifested).IsEqualTo(1)
            .Because("a plugin directory without a manifest must be reported so operators can see it");
        await Assert.That(Directory.Exists(orphan)).IsTrue();
        await Assert.That(sweep.Skipped).IsEqualTo(1);
    }

    /// <summary>
    /// 验证删除失败的备份目录留待下次清扫
    /// </summary>
    [Test]
    public async Task SweepResidue_LockedBackupDirectory_KeepsRoot()
    {
        var storage = CreateStorage();
        var backupRoot = Path.Combine(_tempDirectory, "furion-plugins", ".backup");
        var locked = Path.Combine(backupRoot, "locked");
        Directory.CreateDirectory(locked);
        Directory.CreateDirectory(Path.Combine(backupRoot, "clean"));
        var held = Path.Combine(locked, "held.dll");
        File.WriteAllText(held, "x");

        Func<Task> sweepAndAssert = async () =>
        {
            var sweep = storage.SweepUpgradeResidue(FrozenSet<string>.Empty);
            await Assert.That(sweep.Swept).IsEqualTo(1);
            await Assert.That(sweep.Skipped).IsEqualTo(1);
            await Assert.That(Directory.Exists(locked)).IsTrue();
            await Assert.That(Directory.Exists(backupRoot)).IsTrue();
        };

        if (OperatingSystem.IsWindows())
        {
            using var handle = File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None);
            await sweepAndAssert();
        }
        else
        {
            File.SetAttributes(locked, FileAttributes.ReadOnly);
            try
            {
                await sweepAndAssert();
            }
            finally
            {
                File.SetAttributes(locked, FileAttributes.Normal);
            }
        }
    }

    /// <summary>
    /// 验证备份根目录删除失败留待下次清扫
    /// </summary>
    [Test]
    public async Task SweepResidue_UndeletableRoot_KeepsRoot()
    {
        var storage = CreateStorage();
        var pluginsRoot = Path.Combine(_tempDirectory, "furion-plugins");
        var backupRoot = Path.Combine(pluginsRoot, ".backup");
        Directory.CreateDirectory(Path.Combine(backupRoot, "one"));

        Func<Task> sweepAndAssert = async () =>
        {
            var sweep = storage.SweepUpgradeResidue(FrozenSet<string>.Empty);
            await Assert.That(sweep.Swept).IsEqualTo(1);
            await Assert.That(sweep.Skipped).IsEqualTo(0);
            await Assert.That(Directory.Exists(backupRoot)).IsTrue();
        };

        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(backupRoot, FileAttributes.ReadOnly);
            try
            {
                await sweepAndAssert();
            }
            finally
            {
                File.SetAttributes(backupRoot, FileAttributes.Normal);
            }
        }
        else
        {
            File.SetAttributes(pluginsRoot, FileAttributes.ReadOnly);
            try
            {
                await sweepAndAssert();
            }
            finally
            {
                File.SetAttributes(pluginsRoot, FileAttributes.Normal);
            }
        }
    }

    /// <summary>
    /// 验证解包落地与重复落地覆盖
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StageAsync_ExtractsAndReplaces(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();

        await storage.StageAsync("demo", TestHelpers.Package(("a.txt", "1")), cancellationToken);
        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "furion-plugins", "demo", "a.txt"))).IsEqualTo("1");

        await storage.StageAsync("demo", TestHelpers.Package(("b.txt", "2")), cancellationToken);
        await Assert.That(File.Exists(Path.Combine(_tempDirectory, "furion-plugins", "demo", "a.txt"))).IsFalse();
        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "furion-plugins", "demo", "b.txt"))).IsEqualTo("2");
    }

    /// <summary>
    /// 验证空包流抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StageAsync_NullPackage_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => CreateStorage().StageAsync("demo", null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("package");
    }

    /// <summary>
    /// 验证解包失败不残留半成品与临时目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StageAsync_TraversalPackage_LeavesNoPartialOrStaging(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();
        var root = Path.Combine(_tempDirectory, "furion-plugins");
        using var evil = TestHelpers.Package(("../evil.txt", "x"));

        await Assert.That(() => storage.StageAsync("demo", evil, cancellationToken)).ThrowsExactly<FurionPluginPackageException>();

        await Assert.That(Directory.Exists(Path.Combine(root, "demo"))).IsFalse();
        if (Directory.Exists(root))
        {
            await Assert.That(Directory.GetDirectories(root)).DoesNotContain(directory => Path.GetFileName(directory).StartsWith(".stage-", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// 验证替换失败时保留替换前的版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StageAsync_FailedReplacement_KeepsPreviousVersion(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();
        var demo = Path.Combine(_tempDirectory, "furion-plugins", "demo");
        await storage.StageAsync("demo", TestHelpers.Package(("a.txt", "1")), cancellationToken);
        using var evil = TestHelpers.Package(("../evil.txt", "x"));

        await Assert.That(() => storage.StageAsync("demo", evil, cancellationToken)).ThrowsExactly<FurionPluginPackageException>();

        await Assert.That(File.ReadAllText(Path.Combine(demo, "a.txt"))).IsEqualTo("1");
    }

    /// <summary>
    /// 验证删除目录正常，删除不存在的目录不报错
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_RemovesDirectoryOrIsNoOp(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();
        await storage.StageAsync("demo", TestHelpers.Package(("a.txt", "1")), cancellationToken);

        await storage.DeleteAsync("demo", cancellationToken);
        await Assert.That(Directory.Exists(Path.Combine(_tempDirectory, "furion-plugins", "demo"))).IsFalse();

        await storage.DeleteAsync("missing", cancellationToken);
    }

    /// <summary>
    /// 验证备份移动目录并支持恢复与丢弃
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BackupRestoreDiscard_MovesRestoresAndCleans(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();
        await storage.StageAsync("demo", TestHelpers.Package(("a.txt", "1")), cancellationToken);
        var installPath = storage.GetInstallPath("demo");

        var backupId = storage.Backup("demo");

        await Assert.That(backupId).IsNotNull();
        await Assert.That(Directory.Exists(installPath)).IsFalse();
        storage.RestoreBackup("demo", backupId);
        await Assert.That(File.ReadAllText(Path.Combine(installPath, "a.txt"))).IsEqualTo("1");
        storage.DiscardBackup(backupId);
    }

    /// <summary>
    /// 验证备份缺失目录返回空
    /// </summary>
    [Test]
    public async Task Backup_MissingDirectory_ReturnsNull() => await Assert.That(CreateStorage().Backup("missing")).IsNull();

    /// <summary>
    /// 验证空备份标识与缺失备份都不报错
    /// </summary>
    [Test]
    public void RestoreDiscard_NullOrMissing_AreNoOps()
    {
        var storage = CreateStorage();

        storage.RestoreBackup("demo", null);
        storage.RestoreBackup("demo", "no-such-backup");
        storage.DiscardBackup(null);
        storage.DiscardBackup("no-such-backup");
    }

    /// <summary>
    /// 验证恢复覆盖当前目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RestoreBackup_OverwritesCurrentDirectory(CancellationToken cancellationToken)
    {
        var storage = CreateStorage();
        await storage.StageAsync("demo", TestHelpers.Package(("a.txt", "old")), cancellationToken);
        var backupId = storage.Backup("demo");
        await storage.StageAsync("demo", TestHelpers.Package(("a.txt", "new")), cancellationToken);

        storage.RestoreBackup("demo", backupId);

        await Assert.That(File.ReadAllText(Path.Combine(storage.GetInstallPath("demo"), "a.txt"))).IsEqualTo("old");
    }

    /// <summary>
    /// 验证备份探测只认插件自己的备份目录
    /// </summary>
    [Test]
    public async Task HasBackup_MatchesOwnBackupDirectoryOnly()
    {
        var storage = new FurionFileSystemPluginStorage(new FurionOptions(), new TestHelpers.FakeEnvironment(_tempDirectory));
        var backupRoot = Path.Combine(_tempDirectory, "furion-plugins", ".backup");
        Directory.CreateDirectory(Path.Combine(backupRoot, "demo.0123456789abcdef0123456789abcdef"));
        Directory.CreateDirectory(Path.Combine(backupRoot, "other.0123456789abcdef0123456789abcdef"));

        await Assert.That(storage.HasBackup("demo")).IsTrue();
        await Assert.That(storage.HasBackup("other")).IsTrue();
        await Assert.That(storage.HasBackup("missing")).IsFalse();
        await Assert.That(storage.HasBackup("dem")).IsFalse();
    }

    /// <summary>
    /// 验证覆盖被锁定残留目录时包装为插件包异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StageAsync_LockedPreviousFiles_WrapsPackageException(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsWindows(), "An open file handle blocks deletion only on Windows; read-only permission failures are covered by StageAsync_ReadOnlyPreviousDirectory_WrapsPackageException.");
        var options = new FurionOptions();
        var environment = new TestHelpers.FakeEnvironment(_tempDirectory);
        var storage = new FurionFileSystemPluginStorage(options, environment);
        var destination = Path.Combine(_tempDirectory, "furion-plugins", "demo");
        Directory.CreateDirectory(destination);
        var locked = Path.Combine(destination, "Furion.Sqlite.dll");
        File.WriteAllText(locked, "old");
        using var handle = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None);

        var exception = (await Assert.That(() => storage.StageAsync("demo", TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");

        await Assert.That(exception.Message).Contains("locked");
    }

    /// <summary>
    /// 验证覆盖只读残留目录时包装为插件包异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StageAsync_ReadOnlyPreviousDirectory_WrapsPackageException(CancellationToken cancellationToken)
    {
        var options = new FurionOptions();
        var environment = new TestHelpers.FakeEnvironment(_tempDirectory);
        var storage = new FurionFileSystemPluginStorage(options, environment);
        var destination = Path.Combine(_tempDirectory, "furion-plugins", "demo");
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "old.dll"), "old");
        File.SetAttributes(destination, FileAttributes.ReadOnly);

        try
        {
            var exception = (await Assert.That(() => storage.StageAsync("demo", TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
            await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        }
        finally
        {
            File.SetAttributes(destination, FileAttributes.Normal);
        }
    }
}
