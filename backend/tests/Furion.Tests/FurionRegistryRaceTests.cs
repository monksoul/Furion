// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心同标识竞态测试
/// </summary>
/// <remarks>
/// 同一插件标识的安装与卸载并发时，记录、事件与安装目录必须收敛到一致状态。
/// 一切等待都有上限，不允许挂死。
/// </remarks>
public sealed class FurionRegistryRaceTests
{
    /// <summary>
    /// 验证重建容器不处置在途请求作用域在用的旧容器
    /// </summary>
    /// <remarks>
    /// 请求作用域持有的是旧代际容器。
    /// 重建时立即处置会让后续解析抛 <see cref="ObjectDisposedException" />，并被上层静默降级成无服务。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReRegisterDuringRequest_DoesNotDisposeLiveProvider(CancellationToken cancellationToken)
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        registry.Register("race-rebuild", ServiceDescriptor.Scoped<StableScopedService, StableScopedService>());

        using var liveScope = registry.CreatePluginScope("race-rebuild");
        var before = liveScope.ServiceProvider.GetService(typeof(StableScopedService));
        await Assert.That(before).IsNotNull();

        registry.Register("race-rebuild", ServiceDescriptor.Scoped<StableScopedService, StableScopedService>());
        _ = registry.GetPluginProvider("race-rebuild");

        var after = liveScope.ServiceProvider.GetService(typeof(StableScopedService));
        await Assert.That(after).IsNotNull()
            .Because("An in-flight request scope still holds the previous provider; rebuilding the container must not dispose it.");
    }

    /// <summary>
    /// 重建前已被请求作用域解析的插件作用域服务
    /// </summary>
    private sealed class StableScopedService;

    /// <summary>
    /// 验证并发重装同一插件只保留一条记录与一次安装事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_SamePluginConcurrently_KeepsSingleRecordAndSingleInstalledEvent(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var installedEvents = 0;
        using var subscription = context.Bus.Subscribe<FurionPluginInstalledEvent>((_, _) =>
        {
            Interlocked.Increment(ref installedEvents);
            return Task.CompletedTask;
        });

        var installs = Enumerable.Range(0, 6)
            .Select(_ => Task.Run(
                () => context.Registry.InstallAsync(
                    TestHelpers.PackageWithManifest(TestHelpers.Manifest("race-same", version: "1.0.0")),
                    new FurionInstallOptions { ActivateAfterInstall = false },
                    cancellationToken),
                cancellationToken))
            .ToArray();

        var chains = await Task.WhenAll(installs).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

        foreach (var chain in chains)
        {
            await Assert.That(chain).HasSingleItem();
        }
        var record = (await Assert.That(context.Registry.Installed).HasSingleItem(static item => item.PluginId == "race-same"))!;
        await Assert.That(record.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(Volatile.Read(ref installedEvents)).IsEqualTo(1);
        await Assert.That(context.Registry.PendingRestarts).IsEmpty();
        await Assert.That(context.Registry.PendingCleanup).IsEmpty();
        await Assert.That(Directory.Exists(context.Storage.GetInstallPath("race-same"))).IsTrue();

        await context.Registry.DrainReclamationsAsync(null, cancellationToken);
        context.Storage.SweepUpgradeResidue(new HashSet<string>(StringComparer.Ordinal));
        var root = Path.Combine(context.TempDirectory, "furion-plugins");
        await Assert.That(Directory.GetDirectories(root, ".stage-*")).Count().IsEqualTo(0);
        var backupRoot = Path.Combine(root, ".backup");
        await Assert.That(!Directory.Exists(backupRoot) || Directory.GetFileSystemEntries(backupRoot).Length == 0).IsTrue();
        await Assert.That(Directory.GetDirectories(root, ".pending-upgrade")).Count().IsEqualTo(0);
    }

    /// <summary>
    /// 验证安装与卸载并发后状态一致且无残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_RacingInstall_EndsConsistentAndLeavesNoResidue(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();

        for (var round = 0; round < 5; round++)
        {
            var package = TestHelpers.PackageWithManifest(TestHelpers.Manifest("race-churn", version: "1.0.0"));
            var install = TryAsync(async () =>
            {
                using (package)
                {
                    await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
                }
            });
            var uninstall = TryAsync(() => context.Registry.UninstallAsync("race-churn", null, cancellationToken));
            var failures = await Task.WhenAll(install, uninstall).WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);

            await Assert.That(failures).All(failure => failure is null or FurionPluginOperationException);
        }

        if (context.Registry.IsInstalled("race-churn"))
        {
            await context.Registry.UninstallAsync("race-churn", null, cancellationToken);
        }

        await context.Registry.DrainReclamationsAsync("race-churn", cancellationToken);
        await Assert.That(context.Registry.IsInstalled("race-churn")).IsFalse();
        await Assert.That(context.Registry.PendingCleanup).DoesNotContain("race-churn");
        await Assert.That(context.Registry.PendingRestarts).DoesNotContain(static item => item.PluginId == "race-churn");
        await Assert.That(Directory.Exists(context.Storage.GetInstallPath("race-churn"))).IsFalse();
    }

    /// <summary>
    /// 执行动作并取回失败异常
    /// </summary>
    /// <param name="action">待执行动作</param>
    /// <returns>失败异常，成功时为空</returns>
    private static async Task<Exception?> TryAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
