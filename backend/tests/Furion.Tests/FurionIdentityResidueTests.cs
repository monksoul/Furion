// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using FurionPack::Furion.Pack;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using System.Collections;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Furion.Tests;

/// <summary>
/// 身份插件重载与升级后旧装载上下文登记的测试
/// </summary>
/// <remarks>
/// 身份插件的 EF Core、Sqlite 与 IdentityModel 私有依赖随插件装进可回收装载上下文。
/// 旧副本停用后无法回收，框架按原因登记待重启台账并由宿主重启清理。
/// </remarks>
public sealed class FurionIdentityResidueTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string PluginId = "furion-identity";

    /// <summary>
    /// 初始安装的版本号
    /// </summary>
    private static readonly string s_currentVersion = FurionTestVersions.CurrentFrameworkVersion();

    /// <summary>
    /// 升级用例使用的新版本号
    /// </summary>
    private static readonly string s_upgradedVersion = NextVersion(s_currentVersion);

    /// <summary>
    /// 验证身份插件旧装载上下文被钉住时重载转为待重启并如实登记残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_PinnedOldContext_DefersAndRegistersUnloadRestart(CancellationToken cancellationToken)
    {
        var contentRoot = await CreateIdentityContentRootAsync(cancellationToken);
        try
        {
            using var host = CreateIdentityApp(contentRoot);
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            var pinnedPlugin = host.RuntimeHost.GetPlugin(PluginId);
            var loadContext = PluginResidueAssertions.CaptureLoadContext(host.RuntimeHost, PluginId);
            await host.StartAsync("http://127.0.0.1:0", cancellationToken);
            var reloaded = await host.Registry.ReloadAsync(PluginId, new FurionReloadOptions { AllowSystem = true }, cancellationToken);
            await Assert.That((await Assert.That(reloaded).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
            await Assert.That(host.RuntimeHost.GetAssembly(PluginId)).IsNotNull();
            await AssertUnloadRestartPendingRegistered(host);

            await AssertLoginServedAsync(host, cancellationToken);
            await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);

            await Assert.That(loadContext.IsAlive).IsTrue().Because("The pinned identity load context was unexpectedly collected; revisit the restart-pending expectations.");
            await AssertUnloadRestartPendingRegistered(host);
            await AssertRestartPendingReportWithNativeLibraries(host);
            GC.KeepAlive(pinnedPlugin);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证重载后新副本继续服务，宿主重启清待重启项后身份仍可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_PinnedOldContext_SurvivesHostRestart(CancellationToken cancellationToken)
    {
        var contentRoot = await CreateIdentityContentRootAsync(cancellationToken);
        object? pinnedPlugin = null;
        string? adminPassword = null;
        try
        {
            using (var host = CreateIdentityApp(contentRoot))
            {
                await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
                await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

                pinnedPlugin = host.RuntimeHost.GetPlugin(PluginId);
                var loadContext = PluginResidueAssertions.CaptureLoadContext(host.RuntimeHost, PluginId);
                await host.StartAsync("http://127.0.0.1:0", cancellationToken);
                adminPassword = TestHelpers.ReadInitialAdminPassword(contentRoot);
                var reloaded = await host.Registry.ReloadAsync(PluginId, new FurionReloadOptions { AllowSystem = true }, cancellationToken);

                await Assert.That((await Assert.That(reloaded).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
                await AssertLoginServedAsync(host, cancellationToken, adminPassword);
                await Assert.That(loadContext.IsAlive).IsTrue().Because("The pinned identity load context was unexpectedly collected; revisit the restart-pending expectations.");
                await AssertUnloadRestartPendingRegistered(host);
                GC.KeepAlive(pinnedPlugin);
            }

            using (var restarted = CreateIdentityApp(contentRoot))
            {
                await restarted.StartAsync("http://127.0.0.1:0", cancellationToken);
                await Assert.That(restarted.Registry.Find(PluginId)!.State).IsEqualTo(FurionPluginState.Enabled);
                await Assert.That(restarted.Registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId && restart.Reason == FurionDefaults.PendingRestartReasonUnload);

                await AssertLoginServedAsync(restarted, cancellationToken, adminPassword);
            }

            GC.KeepAlive(pinnedPlugin);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证升级当场回收不了时旧版继续登录并暂存待重启包且零泄漏
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_StagesRestartPending_KeepsPreviousVersion_ServesLogin(CancellationToken cancellationToken)
    {
        var contentRoot = await CreateIdentityContentRootAsync(cancellationToken);
        try
        {
            using var host = CreateIdentityApp(contentRoot);
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            await host.StartAsync("http://127.0.0.1:0", cancellationToken);

            var pinnedPlugin = host.RuntimeHost.GetPlugin(PluginId);
            var loadContext = PluginResidueAssertions.CaptureLoadContext(host.RuntimeHost, PluginId);
            await using var upgradePackage = await CreateUpgradedPackageAsync(cancellationToken);
            var upgraded = await host.Registry.UpgradeAsync(
                upgradePackage,
                new FurionInstallOptions { ChannelTrusted = true, AllowUnsigned = true, AllowSystem = true },
                cancellationToken);

            await Assert.That((await Assert.That(upgraded).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
            await Assert.That(host.Registry.Find(PluginId)!.Manifest.Version).IsEqualTo(s_currentVersion);

            await AssertLoginServedAsync(host, cancellationToken);
            await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);

            await Assert.That(loadContext.IsAlive).IsTrue().Because("The pinned identity load context was unexpectedly collected; revisit the restart-pending expectations.");
            await AssertUpgradeRestartPendingRegistered(host);
            await AssertPendingUpgradeStaged(host);
            await AssertRestartPendingReportWithNativeLibraries(host);
            GC.KeepAlive(pinnedPlugin);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证重载后旧身份模型不进入 MVC 表达式缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_DoesNotRepopulateOldIdentityExpressionCache(CancellationToken cancellationToken)
    {
        var contentRoot = await CreateIdentityContentRootAsync(cancellationToken);
        try
        {
            using var host = CreateIdentityApp(contentRoot);
            await using var package = await TestHelpers.PackStagingAsync(PluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            await host.StartAsync("http://127.0.0.1:0", cancellationToken);

            var oldAssembly = host.RuntimeHost.GetAssembly(PluginId)!;
            var oldModelType = oldAssembly.GetType("Furion.Identity.Models.CreateRoleRequest", throwOnError: true)!;

            _ = await host.Registry.ReloadAsync(PluginId, new FurionReloadOptions { AllowSystem = true }, cancellationToken);
            await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);

            var count = ReadIdentityExpressionCacheCount(oldModelType);
            await Assert.That(count).IsEqualTo(0).Because("the old identity model type must not be cached after the reload.");

            await AssertLoginServedAsync(host, cancellationToken);
            var countAfterLogin = ReadIdentityExpressionCacheCount(oldModelType);
            await Assert.That(countAfterLogin).IsEqualTo(0).Because("a login request must not cache the old identity model type.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 经登录入口验证登录与当前用户读取
    /// </summary>
    /// <param name="host">测试宿主</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="adminPassword">已读取的初始管理员口令，空时从内容根读取</param>
    private static async Task AssertLoginServedAsync(TestHelpers.FurionTestApp host, CancellationToken cancellationToken, string? adminPassword = null)
    {
        using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
        var contentRoot = host.ContentRoot;
        adminPassword ??= TestHelpers.ReadInitialAdminPassword(contentRoot);

        using var login = await client.PostAsync(
            $"/furion/auth/{PluginId}/login",
            new StringContent($"{{\"username\":\"furion\",\"password\":\"{adminPassword}\"}}", Encoding.UTF8, "application/json"),
            cancellationToken);
        TestContext.Current!.Output.WriteLine("[login] post returned");
        await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
        var accessToken = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
        await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var me = await client.SendAsync(meRequest, cancellationToken);
        TestContext.Current!.Output.WriteLine("[login] me returned");
        await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    /// <summary>
    /// 断言待重启台账存在身份插件的卸载条目
    /// </summary>
    /// <param name="host">测试宿主</param>
    private static async Task AssertUnloadRestartPendingRegistered(TestHelpers.FurionTestApp host)
    {
        var entry = (await Assert.That(host.Registry.PendingRestarts).HasSingleItem(restart => restart.PluginId == PluginId))!;
        await Assert.That(entry.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
    }

    /// <summary>
    /// 断言待重启台账存在身份插件的升级条目，版本为新版本
    /// </summary>
    /// <param name="host">测试宿主</param>
    private static async Task AssertUpgradeRestartPendingRegistered(TestHelpers.FurionTestApp host)
    {
        var entry = (await Assert.That(host.Registry.PendingRestarts).HasSingleItem(restart => restart.PluginId == PluginId && restart.Reason == FurionDefaults.PendingRestartReasonUpgrade))!;
        await Assert.That(entry.Version).IsEqualTo(s_upgradedVersion);
    }

    /// <summary>
    /// 断言新副本已暂存到待重启升级目录
    /// </summary>
    /// <param name="host">测试宿主</param>
    private static async Task AssertPendingUpgradeStaged(TestHelpers.FurionTestApp host)
    {
        var installPath = host.Registry.Find(PluginId)!.InstallPath;
        var stagedManifest = Path.Combine(Path.GetDirectoryName(installPath)!, ".pending-upgrade", PluginId, FurionDefaults.ManifestFileName);
        await Assert.That(File.Exists(stagedManifest)).IsTrue().Because("The upgraded copy must be staged in the pending-upgrade directory.");
    }

    /// <summary>
    /// 断言身份插件的残留诊断报告为待重启且只报原生库持有源
    /// </summary>
    /// <param name="host">测试宿主</param>
    private static async Task AssertRestartPendingReportWithNativeLibraries(TestHelpers.FurionTestApp host)
    {
        var report = host.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>().Find(PluginId);
        await Assert.That(report).IsNotNull();
        await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.RestartPending);
        await Assert.That(report.Leaks.Select(static leak => leak.Source))
            .IsEquivalentTo([FurionPluginResidueSources.NativeLibraries]);
    }

    /// <summary>
    /// 复制身份插件暂存目录并抬升清单版本后打成升级包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新版本插件包内存流</returns>
    private static async Task<MemoryStream> CreateUpgradedPackageAsync(CancellationToken cancellationToken)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "_plugin-staging", PluginId);
        var staging = TestHelpers.CreateTempDirectory();
        try
        {
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(staging, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }

            var manifestPath = Path.Combine(staging, "furion-plugin.json");
            var manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken))!;
            manifest["version"] = s_upgradedVersion;
            await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString(), cancellationToken);

            var outputPath = Path.Combine(Path.GetTempPath(), "furion-" + Guid.NewGuid().ToString("N") + ".fpkg");
            try
            {
                await new FurionPacker().PackAsync(
                    new FurionPackOptions { SourceDirectory = staging, OutputPath = outputPath },
                    cancellationToken);
                return new MemoryStream(await File.ReadAllBytesAsync(outputPath, cancellationToken));
            }
            finally
            {
                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(staging);
        }
    }

    /// <summary>
    /// 创建带身份插件配置的临时内容根目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内容根目录路径</returns>
    private static async Task<string> CreateIdentityContentRootAsync(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        return contentRoot;
    }

    /// <summary>
    /// 创建身份插件测试宿主，启动超时 30 秒
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    /// <returns>测试宿主</returns>
    private static TestHelpers.FurionTestApp CreateIdentityApp(string contentRoot) =>
        TestHelpers.CreateApp(
            contentRoot,
            options =>
            {
                options.PluginHost.DeveloperScanEnabled = false;
                options.PluginHost.DeveloperDirectory = null;
                options.PluginHost.DataDirectory = Path.Combine(contentRoot, "furion-data");
                options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(30);
                options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(15);
                options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(15);
                options.PluginHost.UnloadPollInterval = TimeSpan.FromMilliseconds(50);
            },
            environmentName: "Development");

    /// <summary>
    /// 读取角色请求类型的表达式缓存条目数
    /// </summary>
    /// <param name="modelType">角色请求类型</param>
    /// <returns>缓存条目数</returns>
    private static int ReadIdentityExpressionCacheCount(Type modelType)
    {
        var compilerType = typeof(IModelExpressionProvider).Assembly.GetType(
            "Microsoft.AspNetCore.Mvc.ViewFeatures.CachedExpressionCompiler+Compiler`2",
            throwOnError: true)!;
        var closedType = compilerType.MakeGenericType(modelType, typeof(string));
        var count = 0;
        foreach (var field in closedType.GetFields(BindingFlags.NonPublic | BindingFlags.Static))
        {
            if (field.GetValue(null) is IDictionary dictionary)
            {
                count += dictionary.Count;
            }
        }

        return count;
    }

    /// <summary>
    /// 生成下一个预览版本号
    /// </summary>
    /// <param name="version">当前版本号</param>
    /// <returns>版本号末段加一后的字符串</returns>
    private static string NextVersion(string version)
    {
        var segmentStart = version.LastIndexOf('.') + 1;
        if (segmentStart <= 0 || segmentStart >= version.Length)
        {
            return version + ".1";
        }

        var current = int.Parse(version[segmentStart..], CultureInfo.InvariantCulture);
        return version[..segmentStart] + (current + 1).ToString(CultureInfo.InvariantCulture);
    }
}
