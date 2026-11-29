// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 待重启升级应用后的挂载槽缓存测试
/// </summary>
/// <remarks>
/// 升级清单换了挂载槽位后，注册中心的根槽与管理槽缓存必须跟着重算。
/// 缓存不刷新时新槽位占位不被识别，其他插件还能抢占同一个槽。
/// </remarks>
public sealed class FurionPluginRegistryMountCacheTests
{
    /// <summary>
    /// 验证待重启升级换根槽后根槽占位立即生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePendingAsync_StagedUpgradeChangesRootSlot_RefreshesMountCache(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(environmentName: "Production");
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        StageRootMountUpgrade(testContext, "demo", "2.0.0");
        testContext.Ledger.RegisterRestart("demo", "2.0.0", FurionDefaults.PendingRestartReasonUpgrade);

        await testContext.Registry.ActivatePendingAsync(cancellationToken);

        var upgraded = testContext.Registry.Find("demo");
        await Assert.That(upgraded).IsNotNull();
        await Assert.That(upgraded!.Manifest.MountAt).IsEqualTo(FurionPluginMountSlot.Root);
        var other = new FurionPluginManifest
        {
            Id = "other",
            Name = "other-name",
            Version = "1.0.0",
            Entry = "other.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        var exception = (await Assert.That(async () => await testContext.InstallAsync(other, cancellationToken: cancellationToken))
            .ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginRootMountOccupiedCode);
    }

    /// <summary>
    /// 验证安装回滚后不再把已回滚插件当作根槽占位者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallRollback_DoesNotLeaveStaleRootOccupier(CancellationToken cancellationToken)
    {
        var store = new FailNextSaveStore();
        using var testContext = new RegistryTestContext(store: store, environmentName: "Production");

        var root = new FurionPluginManifest
        {
            Id = "root-a",
            Name = "root-a",
            Version = "1.0.0",
            Entry = "root-a.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        store.FailNextSave = true;
        var failed = await Assert.That(async () => await testContext.InstallAsync(root, cancellationToken: cancellationToken))
            .ThrowsExactly<IOException>();
        await Assert.That(failed!.Message).Contains("probe");

        await Assert.That(testContext.Registry.Find("root-a")).IsNull();
        await Assert.That(((IFurionPluginRegistry)testContext.Registry).FindActiveRootMount()).IsNull()
            .Because("a rolled back install must not stay in the active root mount cache.");

        var other = new FurionPluginManifest
        {
            Id = "root-b",
            Name = "root-b",
            Version = "1.0.0",
            Entry = "root-b.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(other, cancellationToken: cancellationToken);
        await Assert.That(((IFurionPluginRegistry)testContext.Registry).FindActiveRootMount()!.PluginId).IsEqualTo("root-b");
    }

    /// <summary>
    /// 验证进程意外退出转 Failed 后不再作为活跃根槽占位者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExternalProcessUnexpectedExit_FailedRecord_NotServedAsActiveRoot(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(environmentName: "Production");
        var root = new FurionPluginManifest
        {
            Id = "root-c",
            Name = "root-c",
            Version = "1.0.0",
            Entry = "root-c.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(root, cancellationToken: cancellationToken);
        await Assert.That(((IFurionPluginRegistry)testContext.Registry).FindActiveRootMount()!.PluginId).IsEqualTo("root-c");

        await ((IFurionPluginActivationContext)testContext.Registry).HandleExternalProcessUnexpectedExitAsync("root-c", 1);

        await Assert.That(testContext.Registry.Find("root-c")!.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(((IFurionPluginRegistry)testContext.Registry).FindActiveRootMount()).IsNull()
            .Because("a failed plugin must not be served as the active root mount.");

        var other = new FurionPluginManifest
        {
            Id = "root-d",
            Name = "root-d",
            Version = "1.0.0",
            Entry = "root-d.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(other, cancellationToken: cancellationToken);
        await Assert.That(((IFurionPluginRegistry)testContext.Registry).FindActiveRootMount()!.PluginId).IsEqualTo("root-d");
    }

    /// <summary>
    /// 首次保存抛错、之后正常的插件记录存储
    /// </summary>
    private sealed class FailNextSaveStore : IFurionPluginStore
    {
        /// <summary>
        /// 内层进程内记录存储
        /// </summary>
        private readonly FurionInMemoryPluginStore _inner = new();

        /// <summary>
        /// 下一次保存是否失败
        /// </summary>
        public bool FailNextSave { get; set; }

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken) => _inner.LoadAsync(cancellationToken);

        /// <inheritdoc />
        /// <exception cref="IOException">被要求失败时抛出</exception>
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            if (FailNextSave)
            {
                FailNextSave = false;
                throw new IOException("probe: record save failed once.");
            }

            return _inner.SaveAsync(record, cancellationToken);
        }

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) => _inner.DeleteAsync(pluginId, cancellationToken);
    }

    /// <summary>
    /// 写入指定版本的待重启升级副本
    /// </summary>
    /// <remarks>
    /// 副本清单切换到根挂载槽位，用于验证挂载槽缓存刷新。
    /// </remarks>
    /// <param name="testContext">测试上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">副本版本</param>
    private static void StageRootMountUpgrade(RegistryTestContext testContext, string pluginId, string version)
    {
        var staged = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId + "-name",
            Version = version,
            Entry = pluginId + ".dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        var directory = Path.Combine(testContext.TempDirectory, testContext.Options.PluginHost.InstallDirectory,
            ".pending-upgrade", pluginId);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(staged));
        File.WriteAllText(Path.Combine(directory, staged.Entry), "staged");
        TestHelpers.WriteStagedUpgradeIntegrity(testContext.Options, testContext.TempDirectory, pluginId, directory);
    }
}
