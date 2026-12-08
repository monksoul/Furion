// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 严格信任策略下一次性放行升级的可见性测试
/// </summary>
/// <remarks>
/// 一次性 <c>AllowUnsigned</c> 只覆盖本次安装授权，不写入持久信任。
/// 升级时旧副本未回收则暂存待重启，暂存副本在应用期按安装期同一信任策略判定。
/// 信任判定拒绝时本次升级直接失败并返回未签名信任错误码。
/// </remarks>
public sealed class FurionPluginPendingUpgradeTrustTests
{
    /// <summary>
    /// 被钉住的旧副本入口程序集
    /// </summary>
    private static Assembly? s_pinnedAssembly;

    /// <summary>
    /// 验证严格策略一次性放行升级不会静默丢弃
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    [Category(FurionTestCategories.GcTiming)]
    public async Task StrictOneTimeAllowUnsignedDeferredUpgrade_IsNotSilentlyDropped(CancellationToken cancellationToken)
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
        var exception = (await Assert.That(async () => await testContext.Registry.UpgradeAsync(
                TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo", version: "2.0.0")),
                new FurionInstallOptions { AllowUnsigned = true },
                cancellationToken))
            .ThrowsExactly<FurionPluginOperationException>())!;
        stopwatch.Stop();

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginTrustUnsignedCode)
            .Because("the upgrade must fail now with the same trust denial the deferred apply would raise, instead of being staged and silently dropped at restart.");
        await Assert.That(stopwatch.Elapsed < options.PluginHost.UnloadTimeout + TimeSpan.FromSeconds(2)).IsTrue()
            .Because($"the upgrade must fail within the configured reclamation window plus a small margin, but took {stopwatch.Elapsed}.");
        await Assert.That(testContext.Registry.Find("demo")!.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(testContext.Storage.PendingUpgradeExists("demo")).IsFalse();
        await Assert.That(testContext.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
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
