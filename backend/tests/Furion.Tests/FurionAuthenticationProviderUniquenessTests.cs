// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 多身份域提供方并存的测试
/// </summary>
/// <remarks>
/// 多个插件可同时提供认证守门，各自保持独立实例。
/// 不提供认证契约的插件照常激活。
/// </remarks>
public sealed class FurionAuthenticationProviderUniquenessTests
{
    /// <summary>
    /// 验证两个认证插件可同时激活并各自提供守门
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SecondAuthProviderPlugin_ActivatesAlongsideFirst(CancellationToken cancellationToken)
    {
        using var host = TestHelpers.CreateApp(environmentName: "Development");
        await using var identity = await TestHelpers.PackStagingAsync("acme-minimal-identity", cancellationToken: cancellationToken);
        await using var signalr = await TestHelpers.PackStagingAsync("signalr-plugin", cancellationToken: cancellationToken);

        await Assert.That(await host.Registry.TryInstallBundledAsync(identity, cancellationToken)).IsTrue();
        await Assert.That(await host.Registry.TryInstallBundledAsync(signalr, cancellationToken)).IsTrue();
        await Assert.That(host.Registry.Find("acme-minimal-identity") is { State: FurionPluginState.Enabled }).IsTrue();
        await Assert.That(host.Registry.Find("signalr-plugin") is { State: FurionPluginState.Enabled }).IsTrue();

        var firstGate = host.DynamicRegistry.GetPluginService("acme-minimal-identity", typeof(IFurionAuthenticationGate));
        var secondGate = host.DynamicRegistry.GetPluginService("signalr-plugin", typeof(IFurionAuthenticationGate));
        await Assert.That(firstGate).IsNotNull();
        await Assert.That(firstGate!.GetType().Name).IsEqualTo("MinimalIdentityGate");
        await Assert.That(secondGate).IsNotNull();
        await Assert.That(secondGate!.GetType().Name).IsEqualTo("SignalRSpikeGate");
    }

    /// <summary>
    /// 验证不提供认证契约的插件在守门插件之后照常激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NonProviderPlugin_AfterAuthProvider_ActivatesWithoutConflict(CancellationToken cancellationToken)
    {
        using var host = TestHelpers.CreateApp(environmentName: "Development");
        await using var identity = await TestHelpers.PackStagingAsync("acme-minimal-identity", cancellationToken: cancellationToken);
        await using var openapi = await TestHelpers.PackStagingAsync("openapi-plugin", cancellationToken: cancellationToken);

        await Assert.That(await host.Registry.TryInstallBundledAsync(identity, cancellationToken)).IsTrue();
        await Assert.That(await host.Registry.TryInstallBundledAsync(openapi, cancellationToken)).IsTrue();

        var record = host.Registry.Find("openapi-plugin");
        await Assert.That(record).IsNotNull();
        await Assert.That(record!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证只有一个认证插件时守门正常解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SingleAuthProviderPlugin_ResolvesItsGate(CancellationToken cancellationToken)
    {
        using var host = TestHelpers.CreateApp(environmentName: "Development");
        await using var signalr = await TestHelpers.PackStagingAsync("signalr-plugin", cancellationToken: cancellationToken);

        await Assert.That(await host.Registry.TryInstallBundledAsync(signalr, cancellationToken)).IsTrue();
        await Assert.That(host.Registry.Find("signalr-plugin") is { State: FurionPluginState.Enabled }).IsTrue();

        var gate = host.DynamicRegistry.GetPluginService("signalr-plugin", typeof(IFurionAuthenticationGate));
        await Assert.That(gate!.GetType().Name).IsEqualTo("SignalRSpikeGate");
    }
}
