// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 认证提供方唯一性的测试
/// </summary>
/// <remarks>
/// 一个宿主只允许一个插件提供认证守门、令牌签发与令牌吊销。
/// 登录方案不受这条限制，同一插件可以对外提供多个登录提供方。
/// </remarks>
public sealed class FurionAuthenticationProviderUniquenessTests
{
    /// <summary>
    /// 验证第二个认证插件激活失败并指出冲突插件
    /// </summary>
    /// <remarks>
    /// 第一个插件的守门继续生效，安装动作不能替换已经生效的令牌校验器。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SecondAuthProviderPlugin_FailsActivation_WithConflictPluginId(CancellationToken cancellationToken)
    {
        using var host = TestHelpers.CreateApp(environmentName: "Development");
        await using var identity = await TestHelpers.PackStagingAsync("acme-minimal-identity", cancellationToken: cancellationToken);
        await using var signalr = await TestHelpers.PackStagingAsync("signalr-plugin", cancellationToken: cancellationToken);

        await Assert.That(await host.Registry.TryInstallBundledAsync(identity, cancellationToken)).IsTrue();
        await Assert.That(host.Registry.Find("acme-minimal-identity") is { State: FurionPluginState.Enabled }).IsTrue();

        await Assert.That(await host.Registry.TryInstallBundledAsync(signalr, cancellationToken)).IsTrue();
        var conflicted = host.Registry.Find("signalr-plugin");
        await Assert.That(conflicted).IsNotNull();
        await Assert.That(conflicted!.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(conflicted.Failure).Contains("acme-minimal-identity");

        var gate = host.DynamicRegistry.GetDynamicService(typeof(IFurionAuthenticationGate));
        await Assert.That(gate).IsNotNull();
        await Assert.That(gate!.GetType().Name).IsEqualTo("MinimalIdentityGate");
    }

    /// <summary>
    /// 验证不提供认证契约的插件在守门插件之后照常激活
    /// </summary>
    /// <remarks>
    /// 唯一性约束只针对提供认证守门、令牌签发与令牌吊销的插件。
    /// 未提供这些契约的插件不能被别的插件的归属误判成冲突。
    /// </remarks>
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

        var gate = host.DynamicRegistry.GetDynamicService(typeof(IFurionAuthenticationGate));
        await Assert.That(gate!.GetType().Name).IsEqualTo("SignalRSpikeGate");
    }
}
