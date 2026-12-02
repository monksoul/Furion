// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 停用失败时的待重启登记与装载上下文跟踪
/// </summary>
/// <remarks>
/// 停用抛错时插件仍在运行，必须保留装载上下文弱引用并登记待重启。
/// 否则清扫会把仍在运行的插件当成已回收。
/// </remarks>
public sealed class FurionPluginDeactivationBookkeepingTests
{
    /// <summary>
    /// 被钉住的插件入口程序集副本
    /// </summary>
    private static Assembly? s_pinnedAssembly;

    /// <summary>
    /// 验证卸载时停用抛错后仍跟踪装载上下文并登记待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_WhenHostDeactivationThrows_KeepsLoadContextTracked(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;
        testContext.Host.DeactivateError = new InvalidOperationException("injected deactivation failure");

        await Assert.That(async () => await testContext.Registry.UninstallAsync("demo", null, cancellationToken)).ThrowsExactly<InvalidOperationException>();

        await Assert.That(testContext.Registry.TryGetTrackedLoadContext("demo", out var contextReference)).IsTrue()
            .Because("a failed uninstall must keep the live load context tracked so the pending restart is truthful.");
        await Assert.That(contextReference).IsNotNull();
        await Assert.That(testContext.Ledger.GetRestarts()).Contains(entry =>
            entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUnload);
    }

    /// <summary>
    /// 验证禁用时停用抛错后仍跟踪装载上下文并登记待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_WhenHostDeactivationThrows_KeepsLoadContextTracked(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;
        testContext.Host.DeactivateError = new InvalidOperationException("injected deactivation failure");

        await Assert.That(async () => await testContext.Registry.DisableAsync("demo", null, cancellationToken)).ThrowsExactly<InvalidOperationException>();

        await Assert.That(testContext.Registry.TryGetTrackedLoadContext("demo", out var contextReference)).IsTrue()
            .Because("a failed disable must keep the live load context tracked so the pending restart is truthful.");
        await Assert.That(contextReference).IsNotNull();
        await Assert.That(testContext.Ledger.GetRestarts()).Contains(entry =>
            entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonDisable);
    }

    /// <summary>
    /// 验证重载时停用抛错后仍跟踪装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_WhenHostDeactivationThrows_KeepsLoadContextTracked(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), cancellationToken: cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;
        testContext.Host.DeactivateError = new InvalidOperationException("injected deactivation failure");

        await Assert.That(async () => await testContext.Registry.ReloadAsync("demo", null, cancellationToken)).ThrowsExactly<InvalidOperationException>();

        await Assert.That(testContext.Registry.TryGetTrackedLoadContext("demo", out var contextReference)).IsTrue()
            .Because("a failed reload must keep the live load context tracked so the pending restart is truthful.");
        await Assert.That(contextReference).IsNotNull();
    }

    /// <summary>
    /// 把测试插件装入被钉住的可回收装载上下文
    /// </summary>
    /// <returns>清空钉住并卸载上下文的句柄</returns>
    private static PinnedLoadContext PinLoadContext()
    {
        var loadContext = new AssemblyLoadContext("pinned-deactivation-bookkeeping", isCollectible: true);
        s_pinnedAssembly = loadContext.LoadFromAssemblyPath(
            Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.dll"));
        return new PinnedLoadContext(loadContext);
    }

    /// <summary>
    /// 被钉住的装载上下文句柄
    /// </summary>
    /// <param name="Context">装载上下文</param>
    private sealed record PinnedLoadContext(AssemblyLoadContext Context) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            s_pinnedAssembly = null;
            Context.Unload();
        }
    }
}
