// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 卸载崩溃窗口孤儿安装目录的测试
/// </summary>
/// <remarks>
/// 卸载先删记录后删目录，进程在中间崩溃会留下没有记录的安装目录。
/// 启动清理须删除没有记录的孤儿安装目录。
/// </remarks>
public sealed class FurionPluginOrphanInstallTests
{
    /// <summary>
    /// 验证启动清理删除没有记录的孤儿安装目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Startup_AfterCrashWindow_RemovesDirectoryWithoutRecord(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var installPath = context.Storage.GetInstallPath("orphan-plugin");
        Directory.CreateDirectory(installPath);
        File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), "{}");

        await context.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(installPath)).IsFalse()
            .Because("a plugin directory without an install record is a crash-window orphan and must be removed at startup");
    }

    /// <summary>
    /// 验证瞬时读取失败的记录对应的安装目录不被孤儿清扫删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_UnreadableRecord_KeepsInstallDirectory(CancellationToken cancellationToken)
    {
        var tempDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            var environment = new TestHelpers.FakeEnvironment(tempDirectory);
            var store = new FurionFileSystemPluginStore(options, environment);
            using var context = new RegistryTestContext(options: options, tempDirectory: tempDirectory, store: store);
            var installPath = context.Storage.GetInstallPath("unreadable-plugin");
            Directory.CreateDirectory(installPath);
            File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), "{}");
            var recordsDirectory = Path.Combine(tempDirectory, options.PluginHost.DataDirectory, "records");
            Directory.CreateDirectory(recordsDirectory);
            var recordPath = Path.Combine(recordsDirectory, "unreadable-plugin.json");
            File.WriteAllText(recordPath, "{}");

            using (new FileStream(recordPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await context.Registry.SweepPendingCleanupAsync(cancellationToken);
            }

            await Assert.That(store.QuarantinedPluginIds).Contains("unreadable-plugin")
                .Because("a record that cannot be read for a moment must still protect its install directory.");
            await Assert.That(Directory.Exists(installPath)).IsTrue()
                .Because("deleting the install directory on a transient read failure would lose plugin files permanently.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(tempDirectory);
        }
    }

    /// <summary>
    /// 验证隔离记录对应的安装目录不被孤儿清扫删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_QuarantinedRecord_KeepsInstallDirectory(CancellationToken cancellationToken)
    {
        var tempDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            var environment = new TestHelpers.FakeEnvironment(tempDirectory);
            var store = new FurionFileSystemPluginStore(options, environment);
            using var context = new RegistryTestContext(options: options, tempDirectory: tempDirectory, store: store);
            var installPath = context.Storage.GetInstallPath("quarantined-plugin");
            Directory.CreateDirectory(installPath);
            File.WriteAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName), "{}");
            var recordsDirectory = Path.Combine(tempDirectory, options.PluginHost.DataDirectory, "records");
            Directory.CreateDirectory(recordsDirectory);
            File.WriteAllText(Path.Combine(recordsDirectory, "quarantined-plugin.json"), "{ not-json");

            await context.Registry.SweepPendingCleanupAsync(cancellationToken);

            await Assert.That(store.QuarantinedPluginIds).Contains("quarantined-plugin");
            await Assert.That(Directory.Exists(installPath)).IsTrue()
                .Because("a quarantined install record still backs its install directory; sweeping it would lose the plugin files.");
            await Assert.That(File.Exists(Path.Combine(recordsDirectory, "quarantined-plugin.json.invalid"))).IsTrue()
                .Because("the unreadable record is preserved under the quarantine name.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(tempDirectory);
        }
    }

    /// <summary>
    /// 验证孤儿清扫保留已知插件目录与未知非插件目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepOrphanInstalls_PreservesKnownAndForeignDirectories(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var knownPath = context.Storage.GetInstallPath("known-plugin");
        var foreignPath = Path.Combine(context.TempDirectory, context.Options.PluginHost.InstallDirectory, "notes");
        var orphanPath = context.Storage.GetInstallPath("orphan-plugin");
        Directory.CreateDirectory(knownPath);
        Directory.CreateDirectory(foreignPath);
        Directory.CreateDirectory(orphanPath);
        File.WriteAllText(Path.Combine(knownPath, FurionDefaults.ManifestFileName), "{}");
        File.WriteAllText(Path.Combine(orphanPath, FurionDefaults.ManifestFileName), "{}");

        var result = context.Storage.SweepOrphanInstalls(new HashSet<string>(StringComparer.Ordinal) { "known-plugin" });

        await Assert.That(result.Swept).IsEqualTo(1);
        await Assert.That(Directory.Exists(knownPath)).IsTrue()
            .Because("directories still backed by an install record must be preserved");
        await Assert.That(Directory.Exists(foreignPath)).IsTrue()
            .Because("unknown directories without a plugin manifest are not managed plugin installs");
        await Assert.That(Directory.Exists(orphanPath)).IsFalse();
        await Assert.That(cancellationToken.IsCancellationRequested).IsFalse();
    }
}
