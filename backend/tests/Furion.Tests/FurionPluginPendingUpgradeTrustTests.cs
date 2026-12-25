// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 严格信任策略下一次性放行升级暂存的测试
/// </summary>
/// <remarks>
/// 一次性 <c>AllowUnsigned</c> 只作用于本次安装或升级，不写入持久信任。
/// 旧副本未回收时升级暂存待重启，放行标记随条目保存并在应用后清除。
/// </remarks>
public sealed class FurionPluginPendingUpgradeTrustTests
{
    /// <summary>
    /// 被钉住的旧副本入口程序集
    /// </summary>
    private static Assembly? s_pinnedAssembly;

    /// <summary>
    /// 验证严格策略下放行的升级暂存并记录授权
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    [Category(FurionTestCategories.GcTiming)]
    public async Task StrictOneTimeAllowUnsignedDeferredUpgrade_StagesWithAuthorization(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                UnloadTimeout = TimeSpan.FromSeconds(4)
            }
        };
        using var testContext = new RegistryTestContext(options);
        _ = await testContext.InstallAsync(
            TestHelpers.Manifest("demo"),
            new FurionInstallOptions { AllowUnsigned = true },
            cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;

        var stopwatch = Stopwatch.StartNew();
        var chain = await testContext.Registry.UpgradeAsync(
            TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")),
            new FurionInstallOptions { AllowUnsigned = true },
            cancellationToken);
        stopwatch.Stop();

        await Assert.That(chain).HasSingleItem();
        await Assert.That(chain[0].Manifest.Version).IsEqualTo("1.0.0")
            .Because("the previous version keeps serving until the staged upgrade applies at restart.");
        await Assert.That(stopwatch.Elapsed < options.PluginHost.UnloadTimeout + TimeSpan.FromSeconds(2)).IsTrue()
            .Because($"the upgrade must return within the bounded wait plus a small margin, but took {stopwatch.Elapsed}.");
        await Assert.That(testContext.Storage.PendingUpgradeExists("demo")).IsTrue();
        await Assert.That(testContext.Ledger.GetRestarts()).Contains(entry =>
            entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That(testContext.Ledger.IsRestartAllowedUnsigned("demo", FurionDefaults.PendingRestartReasonUpgrade)).IsTrue();
    }

    /// <summary>
    /// 验证严格策略下未放行的未签名升级被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    [Category(FurionTestCategories.GcTiming)]
    public async Task StrictUnsignedUpgrade_WithoutAllowUnsigned_FailsAndKeepsVersion(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                UnloadTimeout = TimeSpan.FromSeconds(4)
            }
        };
        using var testContext = new RegistryTestContext(options);
        _ = await testContext.InstallAsync(
            TestHelpers.Manifest("demo"),
            new FurionInstallOptions { AllowUnsigned = true },
            cancellationToken);
        using var pinned = PinLoadContext();
        testContext.Host.AssemblyResolver = _ => s_pinnedAssembly;

        var exception = (await Assert.That(async () => await testContext.Registry.UpgradeAsync(
                TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")),
                new FurionInstallOptions(),
                cancellationToken))
            .ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginTrustUnsignedCode);
        await Assert.That(testContext.Registry.Find("demo")!.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(testContext.Storage.PendingUpgradeExists("demo")).IsFalse();
        await Assert.That(testContext.Ledger.GetRestarts()).DoesNotContain(static entry =>
            entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
    }

    /// <summary>
    /// 把测试插件装入被钉住的可回收装载上下文
    /// </summary>
    /// <returns>清空钉住并卸载上下文的句柄</returns>
    private static PinnedLoadContext PinLoadContext()
    {
        var loadContext = new AssemblyLoadContext("pinned-staged-trust", isCollectible: true);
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
