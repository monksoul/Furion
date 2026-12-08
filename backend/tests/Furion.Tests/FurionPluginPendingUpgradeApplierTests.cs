// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 待重启升级应用器的测试
/// </summary>
/// <remarks>
/// 应用过程中写入完整性失败时，暂存副本必须退回待重启目录。
/// </remarks>
public sealed class FurionPluginPendingUpgradeApplierTests
{
    /// <summary>
    /// 验证写入完整性失败时保留待重启副本与台账条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_IntegrityWriteFails_KeepsStagedCopy(CancellationToken cancellationToken)
    {
        const string pluginId = "pending-integrity-failure";
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            var environment = new TestHelpers.FakeEnvironment(root);
            var storage = new FurionFileSystemPluginStorage(options, environment);
            var ledger = new FurionPendingLedger(options, environment, NullLogger<FurionPendingLedger>.Instance);
            var store = new FurionInMemoryPluginStore();
            var installPath = storage.GetInstallPath(pluginId);
            await WritePluginAsync(installPath, pluginId, "1.0.0", "old-entry", cancellationToken);
            await FurionPackageIntegrity.WriteFromDirectoryAsync(installPath, pluginId, options, environment, cancellationToken);
            var pendingPath = storage.GetPendingUpgradePath(pluginId);
            await WritePluginAsync(pendingPath, pluginId, "2.0.0", "new-entry", cancellationToken);
            await FurionPackageIntegrity.WriteFromDirectoryAsync(pendingPath, pluginId, options, environment, cancellationToken);
            await FurionPackageIntegrity.CopyCurrentToStagedAsync(options, environment, pluginId, cancellationToken);
            var integrityPath = FurionPackageIntegrity.GetFilePath(options, environment, pluginId);
            File.Delete(integrityPath);
            _ = Directory.CreateDirectory(integrityPath);
            var previous = new FurionPluginRecord
            {
                PluginId = pluginId,
                Manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = "1.0.0", Entry = pluginId + ".dll" },
                State = FurionPluginState.Enabled,
                InstallPath = installPath,
                InstalledAtUtc = DateTimeOffset.UnixEpoch,
                Entry = pluginId + ".dll"
            };
            await store.SaveAsync(previous, cancellationToken);
            ledger.RegisterRestart(pluginId, "2.0.0", FurionDefaults.PendingRestartReasonUpgrade);
            var applier = new FurionPluginPendingUpgradeApplier(
                storage,
                options,
                environment,
                ledger,
                NullLogger.Instance,
                id => store.LoadAsync(CancellationToken.None).GetAwaiter().GetResult().FirstOrDefault(record => record.PluginId == id), // furion-wait-discipline-ignore: 同步夹具只读本地存储 | 为何有界: 只等待本地文件读取，无外部阻塞
                static (_, _) => { },
                record => store.SaveAsync(record, CancellationToken.None),
                (_, backupId) => storage.DiscardBackup(backupId));

            var applied = await applier.ApplyForPluginAsync(pluginId, cancellationToken);

            await Assert.That(applied).IsFalse()
                .Because("writing the integrity table failed, so the staged upgrade did not complete.");
            await Assert.That(storage.PendingUpgradeExists(pluginId)).IsTrue()
                .Because("the staged copy must return to the pending directory instead of being lost.");
            var stagedManifest = FurionPluginManifestParser.Parse(File.ReadAllText(Path.Combine(pendingPath, FurionDefaults.ManifestFileName)));
            await Assert.That(stagedManifest.Version).IsEqualTo("2.0.0");
            var installedManifest = FurionPluginManifestParser.Parse(File.ReadAllText(Path.Combine(installPath, FurionDefaults.ManifestFileName)));
            await Assert.That(installedManifest.Version).IsEqualTo("1.0.0")
                .Because("the previous version is restored after the failed upgrade.");
            await Assert.That(ledger.GetRestarts()).Contains(restart => restart.PluginId == pluginId && restart.Reason == FurionDefaults.PendingRestartReasonUpgrade);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(root);
        }
    }

    /// <summary>
    /// 写入一个最小插件目录
    /// </summary>
    /// <param name="path">目录路径</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="entryContent">入口文件内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task WritePluginAsync(string path, string pluginId, string version, string entryContent, CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(path);
        var manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = version, Entry = pluginId + ".dll" };
        await File.WriteAllTextAsync(Path.Combine(path, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest), cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(path, pluginId + ".dll"), entryContent, cancellationToken);
    }
}
