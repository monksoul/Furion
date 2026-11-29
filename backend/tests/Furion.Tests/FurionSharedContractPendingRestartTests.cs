// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 共享契约换版后的待重启登记测试
/// </summary>
/// <remarks>
/// 契约程序集进入默认上下文后不能替换，换版必须登记待重启而不是永久失败。
/// </remarks>
public sealed class FurionSharedContractPendingRestartTests
{
    /// <summary>
    /// 验证契约程序集身份变化时登记 contract 待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_SharedContractChanged_RegistersPendingRestart(CancellationToken cancellationToken)
    {
        var installPath = TestHelpers.CreateTempDirectory();
        try
        {
            var host = new TestHelpers.FakePluginHost
            {
                ActivateError = FurionSharedContractException.Changed("Demo.Contracts")
            };
            var options = new FurionOptions();
            options.PluginHost.RequirePackageIntegrity = false;
            using var context = new RegistryTestContext(options, host: host);
            var record = new FurionPluginRecord
            {
                PluginId = "demo",
                Manifest = new FurionPluginManifest
                {
                    Id = "demo",
                    Name = "Demo",
                    Version = "1.0.0",
                    Entry = "demo.dll"
                },
                State = FurionPluginState.Enabled,
                InstallPath = installPath,
                InstalledAt = DateTimeOffset.UnixEpoch
            };
            var service = new FurionPluginActivationService(context.Registry, context.Bus, NullLogger.Instance);

            var result = await service.ActivateAsync(record, cancellationToken);

            await Assert.That(result.State).IsEqualTo(FurionPluginState.Failed);
            var pending = (await Assert.That(context.Ledger.GetRestarts()).HasSingleItem())!;
            await Assert.That(pending.PluginId).IsEqualTo("demo");
            await Assert.That(pending.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonContract);
            var visible = (await Assert.That(context.Registry.PendingRestarts).HasSingleItem())!;
            await Assert.That(visible.PluginId).IsEqualTo("demo");
            await Assert.That(visible.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonContract);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(installPath);
        }
    }
}
