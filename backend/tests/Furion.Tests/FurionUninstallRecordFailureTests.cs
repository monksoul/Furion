// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 卸载持久化记录删除失败后的重启清理测试
/// </summary>
/// <remarks>
/// 记录删除失败后，重启清扫删除记录和安装目录。
/// 清扫根据清理待办删除持久化记录。
/// </remarks>
public sealed class FurionUninstallRecordFailureTests
{
    /// <summary>
    /// 记录删除失败后重启，清扫删除僵尸记录与安装目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_RecordDeleteFailure_ThenRestart_DropsZombieRecordAndDirectory(CancellationToken cancellationToken)
    {
        var root = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(root);
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
        };
        var inner = new FurionFileSystemPluginStore(options, environment);
        var store = new FailingOncePluginStore(inner);

        using var first = new RegistryTestContext(options: options, tempDirectory: root, store: store);
        first.Host.AssemblyResolver = _ => typeof(FurionUninstallRecordFailureTests).Assembly;
        await first.InstallAsync(TestHelpers.Manifest("zombie"), cancellationToken: cancellationToken);
        var installPath = first.Registry.Find("zombie")!.InstallPath;

        await first.Registry.UninstallAsync("zombie", cancellationToken: cancellationToken);
        await first.Registry.DrainReclamationsAsync("zombie", cancellationToken);

        await Assert.That(store.DeleteAttempts).IsEqualTo(1);
        await Assert.That(first.Registry.Find("zombie")).IsNull();
        await Assert.That((await inner.LoadAsync(cancellationToken)).Any(record => record.PluginId == "zombie")).IsTrue()
            .Because("the first delete fails, so the persisted record must still exist before restart.");

        using var second = new RegistryTestContext(options: options, tempDirectory: root, store: store);
        await second.Registry.SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(second.Registry.Find("zombie")).IsNull();
        await Assert.That(Directory.Exists(installPath)).IsFalse();
        await Assert.That(second.Registry.PendingCleanup).IsEmpty();
        await Assert.That(second.Registry.AbandonedCleanups).IsEmpty();
        await Assert.That(store.DeleteAttempts).IsGreaterThanOrEqualTo(2);
    }

    /// <summary>
    /// 第一次删除失败、之后成功的插件记录存储假件
    /// </summary>
    /// <param name="inner">内部插件记录存储</param>
    private sealed class FailingOncePluginStore(IFurionPluginStore inner) : IFurionPluginStore
    {
        /// <summary>
        /// 删除尝试次数
        /// </summary>
        public int DeleteAttempts { get; private set; }

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken) => inner.LoadAsync(cancellationToken);

        /// <inheritdoc />
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken) => inner.SaveAsync(record, cancellationToken);

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            DeleteAttempts++;
            return DeleteAttempts == 1
                ? Task.FromException(new IOException("The plugin record file is still locked."))
                : inner.DeleteAsync(pluginId, cancellationToken);
        }
    }
}
