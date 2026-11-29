// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;

namespace Furion.Tests;

/// <summary>
/// 插件依赖与共享契约端到端测试
/// </summary>
/// <remarks>
/// 提供方插件随包携带共享契约程序集，消费方只声明依赖并编译引用，不复制契约。
/// 在真实宿主上验证依赖顺序、跨插件解析与反向卸载。
/// </remarks>
public sealed class FurionPluginDependencyContractTests
{
    /// <summary>
    /// 依赖缺失时拒绝安装，依赖就绪后消费方可解析提供方服务，卸载按反向顺序归零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DependencyAndSharedContract_ResolveAcrossPlugins_UninstallInReverseOrder(CancellationToken cancellationToken)
    {
        using var app = TestHelpers.CreateApp();
        await app.StartAsync(cancellationToken: cancellationToken);

        using var providerPackage = await TestHelpers.PackStagingAsync("contract-provider", cancellationToken: cancellationToken);
        using var consumerPackage = await TestHelpers.PackStagingAsync("contract-consumer", cancellationToken: cancellationToken);

        var missing = (await Assert.That(async () => await
            app.Registry.InstallAsync(consumerPackage, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginDependencyException>())!;
        await Assert.That(missing.Code).IsEqualTo(FurionPluginDependencyException.MissingCode);
        await Assert.That(app.Registry.IsInstalled("contract-consumer")).IsFalse();

        await app.Registry.InstallAsync(providerPackage, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        consumerPackage.Position = 0;
        await app.Registry.InstallAsync(consumerPackage, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        using var client = new HttpClient();
        var url = app.App.Urls.First() + "/furion/contract-consumer/ping";
        await Assert.That(await TestWait.ForSuccessAsync(client, url, cancellationToken: cancellationToken)).IsEqualTo("pong-from-provider");

        await app.Registry.UninstallAsync("contract-consumer", null, cancellationToken);
        await app.Registry.UninstallAsync("contract-provider", null, cancellationToken);
        await Assert.That(app.Registry.Installed).IsEmpty();
    }
}
