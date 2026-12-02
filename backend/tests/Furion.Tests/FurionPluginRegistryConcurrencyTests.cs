// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心并发操作的对抗测试
/// </summary>
/// <remarks>
/// 同一插件的重载、禁用、升级与卸载并发进入时必须串行化并收敛到单一可解释状态。
/// 不重复落库、不重复登记待重启、最终版本与状态一致。
/// </remarks>
public sealed class FurionPluginRegistryConcurrencyTests
{
    /// <summary>
    /// 验证并发重载与禁用收敛到单条记录且待重启原因不重复
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentReloadAndDisable_ConvergeWithoutDuplicates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);

        var operations = new List<Task>();
        for (var index = 0; index < 2; index++)
        {
            operations.Add(Task.Run(() => AllowedAsync(() => testContext.Registry.ReloadAsync("demo", null, cancellationToken)), cancellationToken));
            operations.Add(Task.Run(() => AllowedAsync(() => testContext.Registry.DisableAsync("demo", null, cancellationToken)), cancellationToken));
        }

        await Task.WhenAll(operations).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        var records = await testContext.Store.LoadAsync(cancellationToken);
        await Assert.That(records.Count(record => record.PluginId == "demo")).IsEqualTo(1);
        var restarts = testContext.Ledger.GetRestarts().Where(entry => entry.PluginId == "demo").ToArray();
        await Assert.That(restarts.Select(entry => entry.Reason).Distinct(StringComparer.Ordinal).Count()).IsEqualTo(restarts.Length);
        await Assert.That(testContext.Registry.Find("demo")).IsNotNull();
    }

    /// <summary>
    /// 验证并发升级与卸载收敛到单条记录或全部移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentUpgradeAndUninstall_ConvergeToSingleState(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"), cancellationToken: cancellationToken);

        var upgrade = Task.Run(() => AllowedAsync(() => testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")),
            null,
            cancellationToken)), cancellationToken);
        var uninstall = Task.Run(() => AllowedAsync(() => testContext.Registry.UninstallAsync("demo", null, cancellationToken)), cancellationToken);
        await Task.WhenAll(upgrade, uninstall).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        var persisted = await testContext.Store.LoadAsync(cancellationToken);
        await Assert.That(persisted.Count(record => record.PluginId == "demo")).IsLessThanOrEqualTo(1);
        var record = testContext.Registry.Find("demo");
        if (record is null)
        {
            await Assert.That(persisted.Any(entry => entry.PluginId == "demo")).IsFalse()
                .Because("a completed uninstall must not leave a persisted record behind.");
            return;
        }

        await Assert.That(record.Manifest.Version.ToString()).IsEqualTo("2.0.0")
            .Because("the surviving record must be the upgraded version.");
        await Assert.That(persisted).HasSingleItem();
        var restarts = testContext.Ledger.GetRestarts().Where(entry => entry.PluginId == "demo").ToArray();
        await Assert.That(restarts.Select(entry => entry.Reason).Distinct(StringComparer.Ordinal).Count()).IsEqualTo(restarts.Length);
    }

    /// <summary>
    /// 执行并发操作，忽略另一操作先完成导致的预期异常
    /// </summary>
    /// <param name="operation">并发管理操作</param>
    private static async Task AllowedAsync(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exception) when (exception is FurionPluginOperationException or FurionPluginNotFoundException)
        {
            _ = exception;
        }
    }
}
