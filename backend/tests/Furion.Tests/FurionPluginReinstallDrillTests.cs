// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 同版本覆盖安装的端到端演练
/// </summary>
/// <remarks>
/// 覆盖安装走真实文件存储与真实注册中心，先退役旧实例再搬走安装目录。
/// 退役时点安装目录仍在原位，暂存失败时旧实例与目录都被回滚恢复。
/// </remarks>
public sealed class FurionPluginReinstallDrillTests
{
    /// <summary>
    /// 验证同版本覆盖安装先退役旧实例，退役时安装目录仍在原位
    /// </summary>
    [Test]
    public async Task Reinstall_SameVersion_DeactivatesOldInstanceWhileFilesRemain()
    {
        using var testContext = new RegistryTestContext();
        var installPath = testContext.Storage.GetInstallPath("demo");
        var presentAtDeactivate = new List<bool>();
        testContext.Host.DeactivateHook = _ => presentAtDeactivate.Add(Directory.Exists(installPath));

        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"), new FurionInstallOptions { ActivateAfterInstall = true });
        await Assert.That(Directory.Exists(installPath)).IsTrue();

        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"), new FurionInstallOptions { ReplaceExisting = true, ActivateAfterInstall = true });

        await Assert.That(presentAtDeactivate).HasSingleItem();
        await Assert.That(presentAtDeactivate[0]).IsTrue().Because("The install directory must still exist when the previous instance is deactivated.");
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await Assert.That(testContext.Registry.Find("demo")!.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证同版本覆盖安装暂存失败时旧实例与安装目录被回滚恢复
    /// </summary>
    [Test]
    public async Task Reinstall_SameVersion_StageFails_RestoresPreviousInstanceAndFiles()
    {
        var environment = new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory());
        var storage = new StageFailingStorage(environment, failOnCall: 2);
        using var testContext = new RegistryTestContext(storage: storage);
        var installPath = storage.GetInstallPath("demo");

        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));

        var exception = (await Assert.That(async () => await
            testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"), new FurionInstallOptions { ReplaceExisting = true })).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).IsEqualTo("Staging the plugin package failed.");
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await Assert.That(Directory.EnumerateFiles(installPath)).IsNotEmpty();
        var record = testContext.Registry.Find("demo");
        await Assert.That(record).IsNotNull();
        await Assert.That(record.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 按调用次数失败的插件文件存储假件
    /// </summary>
    /// <remarks>
    /// 内部包装真实文件系统存储，暂存到指定次数时抛出异常，其余调用全部转发。
    /// </remarks>
    private sealed class StageFailingStorage : IFurionPluginStorage
    {
        /// <summary>
        /// 内部存储
        /// </summary>
        private readonly IFurionPluginStorage _inner;

        /// <summary>
        /// 失败发生在第几次暂存
        /// </summary>
        private readonly int _failOnCall;

        /// <summary>
        /// 已发生的暂存次数
        /// </summary>
        private int _calls;

        /// <summary>
        /// 初始化暂存失败存储
        /// </summary>
        /// <param name="environment">宿主环境</param>
        /// <param name="failOnCall">失败发生在第几次暂存，从 1 开始</param>
        public StageFailingStorage(TestHelpers.FakeEnvironment environment, int failOnCall)
        {
            _inner = new FurionFileSystemPluginStorage(new FurionOptions(), environment);
            _failOnCall = failOnCall;
        }

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => _inner.GetInstallPath(pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => _inner.GetPendingUpgradePath(pluginId);

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">暂存调用达到设定的失败次数时抛出</exception>
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == _failOnCall)
            {
                throw new InvalidOperationException("Staging the plugin package failed.");
            }

            return _inner.StageAsync(pluginId, package, cancellationToken);
        }

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) => _inner.DeleteAsync(pluginId, cancellationToken);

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
