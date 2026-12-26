// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 待清理目录等待重启的测试
/// </summary>
/// <remarks>
/// 待重启插件保留安装目录到宿主重启。
/// 清扫等待期间不删目录，也不累计失败次数。
/// </remarks>
public sealed class FurionPendingCleanupRestartWaitTests
{
    /// <summary>
    /// 验证隔离插件等重启时清扫不删安装目录且不放弃
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_QuarantinedPluginWithPendingRestart_SkipsDeleteAndKeepsEntry(CancellationToken cancellationToken)
    {
        var tempDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var options = CreateOptions();
            using var context = new RegistryTestContext(options, tempDirectory: tempDirectory);
            var installDirectory = context.Storage.GetInstallPath("furion-pinned");
            Directory.CreateDirectory(installDirectory);
            await File.WriteAllTextAsync(Path.Combine(installDirectory, "e_sqlite3.dll"), "locked", cancellationToken);
            context.Host.Quarantined.Add("furion-pinned");
            context.Ledger.RegisterCleanup("furion-pinned", removeData: true, removeRecord: true);
            context.Ledger.RegisterRestart("furion-pinned", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
            var lifecycle = (IFurionPluginRegistryLifecycle)context.Registry;

            for (var sweep = 0; sweep < 3; sweep++)
            {
                await lifecycle.SweepPendingCleanupAsync(cancellationToken);
            }

            await Assert.That(Directory.Exists(installDirectory)).IsTrue()
                .Because("a quarantined plugin keeps its installation directory until the host restart releases its native library.");
            await Assert.That(context.Registry.PendingCleanup).Contains("furion-pinned");
            await Assert.That(context.Registry.AbandonedCleanups).IsEmpty();
            await Assert.That(context.Ledger.GetRestarts()).Contains(static restart => restart.PluginId == "furion-pinned");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(tempDirectory);
        }
    }

    /// <summary>
    /// 验证重启后启动清扫删除遗留安装目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Sweep_AfterRestart_RemovesPendingDirectoryAndCleanupEntry(CancellationToken cancellationToken)
    {
        var tempDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var options = CreateOptions();
            string installDirectory;
            using (var first = new RegistryTestContext(options, tempDirectory: tempDirectory))
            {
                installDirectory = first.Storage.GetInstallPath("furion-pinned");
                Directory.CreateDirectory(installDirectory);
                await File.WriteAllTextAsync(Path.Combine(installDirectory, "e_sqlite3.dll"), "locked", cancellationToken);
                first.Host.Quarantined.Add("furion-pinned");
                first.Ledger.RegisterCleanup("furion-pinned", removeData: true, removeRecord: true);
                first.Ledger.RegisterRestart("furion-pinned", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
                var firstLifecycle = (IFurionPluginRegistryLifecycle)first.Registry;
                await firstLifecycle.SweepPendingCleanupAsync(cancellationToken);
                await Assert.That(Directory.Exists(installDirectory)).IsTrue();
            }

            using var restarted = new RegistryTestContext(options, tempDirectory: tempDirectory);
            await restarted.Registry.SweepPendingCleanupAsync(cancellationToken);

            await Assert.That(Directory.Exists(installDirectory)).IsFalse()
                .Because("the startup sweep removes the pending installation directory once the previous process has exited.");
            await Assert.That(restarted.Registry.PendingCleanup).DoesNotContain("furion-pinned");
            await Assert.That(restarted.Registry.AbandonedCleanups).IsEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(tempDirectory);
        }
    }

    /// <summary>
    /// 创建测试配置
    /// </summary>
    /// <returns>大脑配置</returns>
    private static FurionOptions CreateOptions() => new()
    {
        PluginHost = new FurionPluginHostOptions
        {
            PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            MaxCleanupAttempts = 1
        }
    };
}
