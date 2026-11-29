// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件升级入口测试
/// </summary>
/// <remarks>
/// 验证升级只影响已安装插件。
/// 热插件在运行期换版并发布升级事件，降级默认拒绝。
/// </remarks>
public sealed class FurionPluginUpgradeTests
{
    /// <summary>
    /// 验证升级未安装插件抛未找到异常而不是变成新装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeAsync_NotInstalled_ThrowsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await
            testContext.Registry.UpgradeAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.not_found");
        await Assert.That(exception.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证热插件升级换版、停旧启新并发布携带新旧版本的升级事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeAsync_HotPlugin_ReplacesVersionAndPublishesUpgradedEvent(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));

        var upgraded = new List<FurionPluginUpgradedEvent>();
        var installedAfterSubscribe = new List<FurionPluginInstalledEvent>();
        using var upgradeSub = testContext.Bus.Subscribe<FurionPluginUpgradedEvent>((payload, _) =>
        {
            upgraded.Add(payload);
            return Task.CompletedTask;
        });
        using var installedSub = testContext.Bus.Subscribe<FurionPluginInstalledEvent>((payload, _) =>
        {
            installedAfterSubscribe.Add(payload);
            return Task.CompletedTask;
        });

        testContext.Host.Deactivated.Clear();
        testContext.Host.Activated.Clear();

        var records = await testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")),
            null,
            cancellationToken);

        var record = (await Assert.That(records).HasSingleItem())!;
        await Assert.That(record.Manifest.Version.ToString()).IsEqualTo("2.0.0");
        await Assert.That(testContext.Registry.Find("demo")!.Manifest.Version.ToString()).IsEqualTo("2.0.0");
        await Assert.That(testContext.Host.Deactivated).Contains("demo");
        await Assert.That(testContext.Host.Activated).Contains("demo");

        var upgrade = (await Assert.That(upgraded).HasSingleItem())!;
        await Assert.That(upgrade.PluginId).IsEqualTo("demo");
        await Assert.That(upgrade.FromVersion).IsEqualTo("1.0.0");
        await Assert.That(upgrade.ToVersion).IsEqualTo("2.0.0");
        await Assert.That(installedAfterSubscribe).IsEmpty();
    }

    /// <summary>
    /// 验证升级默认拒绝降级，显式允许后放行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeAsync_Downgrade_DeniedByDefault_AllowedExplicitly(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "2.0.0"));

        var denied = (await Assert.That(async () => await
            testContext.Registry.UpgradeAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "1.0.0")), null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(denied.Code).IsEqualTo("plugin.downgrade_denied");

        var records = await testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "1.0.0")),
            new FurionInstallOptions { AllowDowngrade = true },
            cancellationToken);

        await Assert.That((await Assert.That(records).HasSingleItem())!.Manifest.Version.ToString()).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证已禁用插件升级只替换文件，不改变禁用状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeAsync_DisabledPlugin_ReplacesFileWithoutReactivating(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));
        await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        var upgraded = new List<FurionPluginUpgradedEvent>();
        using var upgradeSub = testContext.Bus.Subscribe<FurionPluginUpgradedEvent>((payload, _) =>
        {
            upgraded.Add(payload);
            return Task.CompletedTask;
        });

        testContext.Host.Activated.Clear();

        var records = await testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")),
            null,
            cancellationToken);

        await Assert.That((await Assert.That(records).HasSingleItem())!.Manifest.Version.ToString()).IsEqualTo("2.0.0");
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Disabled);
        await Assert.That(testContext.Host.Activated).DoesNotContain("demo");
        await Assert.That(testContext.Registry.IsActive("demo")).IsFalse();

        var upgrade = (await Assert.That(upgraded).HasSingleItem())!;
        await Assert.That(upgrade.FromVersion).IsEqualTo("1.0.0");
        await Assert.That(upgrade.ToVersion).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// 验证升级破坏反向依赖者版本约束时被拒绝，现装版本与运行状态不变
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeAsync_BreakingDependent_ThrowsAndKeepsCurrentVersion(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b", version: "2.0.0"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b>=2.0.0"]));

        var upgraded = new List<FurionPluginUpgradedEvent>();
        using var upgradeSub = testContext.Bus.Subscribe<FurionPluginUpgradedEvent>((payload, _) =>
        {
            upgraded.Add(payload);
            return Task.CompletedTask;
        });
        testContext.Host.Deactivated.Clear();

        var exception = (await Assert.That(async () => await testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("b", version: "1.0.0")),
            null,
            cancellationToken)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
        var current = testContext.Registry.Find("b")!;
        await Assert.That(current.Manifest.Version.ToString()).IsEqualTo("2.0.0");
        await Assert.That(current.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Deactivated).DoesNotContain("b");
        await Assert.That(testContext.Registry.IsInstalled("a")).IsTrue();
        await Assert.That(upgraded).IsEmpty();
    }
}
