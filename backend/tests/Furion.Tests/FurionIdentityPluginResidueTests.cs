// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 身份插件卸载后不留残留的测试
/// </summary>
/// <remarks>
/// Windows 上安装目录与数据目录留到宿主重启清理。
/// POSIX 上安装目录在卸载时当场删除。
/// </remarks>
public sealed class FurionIdentityPluginResidueTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string PluginId = "furion-identity";

    /// <summary>
    /// 插件数据目录名
    /// </summary>
    private const string DataDirectoryName = "furion-data";

    /// <summary>
    /// 验证身份插件包不夹带设计时依赖的内容资产
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Pack_IdentityPlugin_ExcludesDesignTimeContentAssets(CancellationToken cancellationToken)
    {
        await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
        using var archive = new ZipArchive(package, ZipArchiveMode.Read);
        await Assert.That(archive.Entries).DoesNotContain(static entry => entry.FullName.Contains("BuildHost-", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证签名密钥不是 32 字节随机 base64 时插件加载失败
    /// </summary>
    /// <remarks>
    /// 失败发生在模块装配期，不等到首个认证请求。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_WeakSigningSecret_MarksPluginFailed(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """{ "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "too-short" } } } }""",
            cancellationToken);
        try
        {
            using var host = TestHelpers.CreateApp(contentRoot);
            await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);

            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            var record = host.Registry.Find(PluginId);

            await Assert.That(record).IsNotNull();
            await Assert.That(record!.State).IsEqualTo(FurionPluginState.Failed);
            await Assert.That(record.Failure).Contains("base64 encoding");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证卸载身份插件后运行时面清空并按台账登记待重启
    /// </summary>
    /// <remarks>
    /// 卸载后服务面、端点与注册记录全部清空。
    /// 私有依赖钉住旧装载上下文时登记待重启与待清理，由宿主重启完成物理清理。
    /// POSIX 上数据目录可能被已删除插件重建，由待清理台账与重启清扫处理。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_IdentityPlugin_ClearsRuntimeSurface_AndFallsBackToRestart(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        try
        {
            using var host = TestHelpers.CreateApp(contentRoot, environmentName: "Development");
            await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);

            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
            var record = host.Registry.Find(PluginId);
            await Assert.That(record is { State: FurionPluginState.Enabled }).IsTrue();

            await Assert.That(ResolveScoped(host, typeof(IFurionAuthenticationGate))).IsNotNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionAuthenticationScheme))).IsNotNull();
            await Assert.That(host.DynamicRegistry.GetDynamicService(typeof(IFurionUserDirectory))).IsNotNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionTokenIssuer))).IsNotNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionTokenRevoker))).IsNotNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionAuthAuditStore))).IsNotNull();

            var dataDirectory = Path.Combine(contentRoot, DataDirectoryName, PluginId);
            await Assert.That(Directory.Exists(dataDirectory)).IsTrue().Because("The identity data directory must exist while the plugin is loaded.");

            await host.StartAsync(cancellationToken: cancellationToken);
            using var loginClient = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            using var login = await loginClient.PostAsync(
                $"/furion/auth/{PluginId}/login",
                new StringContent($"{{\"username\":\"furion\",\"password\":\"{TestHelpers.ReadInitialAdminPassword(contentRoot)}\"}}", Encoding.UTF8, "application/json"),
                cancellationToken);
            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync(cancellationToken));
            var accessToken = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
            await Assert.That(string.IsNullOrWhiteSpace(accessToken)).IsFalse();
            using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/auth/me");
            meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var me = await loginClient.SendAsync(meRequest, cancellationToken);
            await Assert.That(me.StatusCode).IsEqualTo(HttpStatusCode.OK);

            var loadContext = CaptureLoadContext(host.RuntimeHost);
            await host.Registry.UninstallAsync(PluginId, new FurionUninstallOptions { AllowSystem = true, RemoveData = true }, cancellationToken);
            await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);

            await Assert.That(host.Registry.IsInstalled(PluginId)).IsFalse();
            await Assert.That(ResolveScoped(host, typeof(IFurionAuthenticationGate))).IsNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionAuthenticationScheme))).IsNull();
            await Assert.That(host.DynamicRegistry.GetDynamicService(typeof(IFurionUserDirectory))).IsNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionTokenIssuer))).IsNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionTokenRevoker))).IsNull();
            await Assert.That(ResolveScoped(host, typeof(IFurionAuthAuditStore))).IsNull();

            using (var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) })
            {
                using var oldEndpoint = await client.GetAsync("/furion/furion-identity/users", cancellationToken);
                await Assert.That(oldEndpoint.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            }

            var ledger = host.App.Services.GetRequiredService<FurionPendingLedger>();
            var pendingRestart = ledger.GetRestarts().FirstOrDefault(static restart => restart.PluginId == PluginId);
            var residue = host.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>().Find(PluginId);
            await Assert.That(pendingRestart).IsNotNull();
            await Assert.That(pendingRestart!.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonUnload);
            await Assert.That(residue).IsNotNull();
            await Assert.That(residue!.Leaks.Select(static leak => leak.Source))
                .IsEquivalentTo([FurionPluginResidueSources.NativeLibraries]);
            if (OperatingSystem.IsWindows())
            {
                await Assert.That(ledger.GetCleanups()).Contains(PluginId);
                await Assert.That(Directory.Exists(record!.InstallPath)).IsTrue().Because("Windows keeps the install path until the restart finishes the physical cleanup.");
                await Assert.That(Directory.Exists(dataDirectory)).IsTrue().Because("Windows keeps the data directory with the install path until the restart finishes the physical cleanup.");
            }
            else
            {
                await Assert.That(Directory.Exists(record!.InstallPath)).IsFalse().Because("POSIX deletes the install path in place.");
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证卸载后重启宿主清空待重启卸载队列且不再装载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_ThenHostRestart_ClearsUnloadPendingQueue(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            """
            { "Furion": { "Plugins": { "furion-identity": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        try
        {
            using (var host = TestHelpers.CreateApp(contentRoot, environmentName: "Development"))
            {
                await using var package = await PackStagingAsync(PluginId, cancellationToken: cancellationToken);
                await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();
                await host.Registry.UninstallAsync(PluginId, new FurionUninstallOptions { AllowSystem = true, RemoveData = true }, cancellationToken);
                await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);
                await Assert.That(host.Registry.PendingRestarts).Contains(static restart => restart.PluginId == PluginId);
            }

            using var restarted = TestHelpers.CreateApp(contentRoot, environmentName: "Development");
            await Assert.That(restarted.Registry.PendingRestarts).DoesNotContain(static restart => restart.PluginId == PluginId);
            await Assert.That(restarted.Registry.IsInstalled(PluginId)).IsFalse();
            await Assert.That(restarted.DynamicRegistry.GetDynamicService(typeof(IFurionUserDirectory))).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 在新作用域里解析插件作用域服务
    /// </summary>
    /// <param name="host">测试宿主</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>服务实例，未注册时为空</returns>
    private static object? ResolveScoped(TestHelpers.FurionTestApp host, Type serviceType)
    {
        using var scope = host.DynamicRegistry.CreatePluginScope(PluginId);
        return scope.ServiceProvider.GetService(serviceType);
    }

    /// <summary>
    /// 把测试输出下的插件暂存目录用真实打包器打成插件包
    /// </summary>
    /// <param name="stagingFolder">暂存目录名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    private static Task<MemoryStream> PackStagingAsync(string stagingFolder, CancellationToken cancellationToken)
        => TestHelpers.PackStagingAsync(stagingFolder, cancellationToken: cancellationToken);

    /// <summary>
    /// 断言插件已装载并创建装载上下文弱引用
    /// </summary>
    /// <param name="host">运行宿主</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CaptureLoadContext(FurionPluginRuntimeHost host) =>
        PluginResidueAssertions.CaptureLoadContext(host, PluginId);

    /// <summary>
    /// 等装载上下文在限定时间内被回收
    /// </summary>
    /// <param name="loadContext">装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static Task AssertCollectedAsync(WeakReference loadContext, CancellationToken cancellationToken) =>
        PluginResidueAssertions.AssertCollectedAsync(loadContext, "The identity plugin load context was not collected after uninstall.", cancellationToken);
}
