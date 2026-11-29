// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using System.Collections;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件自停用请求结束后回收装载上下文的测试
/// </summary>
/// <remarks>
/// 停用请求来自插件自己的请求，入口与装载上下文在请求结束后释放。
/// 用例与串行宿主资源用例共用锁。
/// </remarks>
public sealed class FurionPluginRuntimeHostSelfDeactivateTests
{
    /// <summary>
    /// 被测插件标识
    /// </summary>
    private const string PluginId = "self-deactivate-plugin";

    /// <summary>
    /// 验证插件自停用请求结束后回收装载上下文且不留待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SelfRequestDeactivation_AfterRequestCompletes_ReclaimsLoadContext(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(2);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(2);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(15);
            options.PluginHost.UnloadPollInterval = TimeSpan.FromMilliseconds(50);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var tracker = furionApp.App.Services.GetRequiredService<FurionPluginRequestTracker>();
        var accessor = furionApp.App.Services.GetRequiredService<IHttpContextAccessor>();
        var diagnoser = furionApp.App.Services.GetRequiredService<FurionPluginResidueDiagnoser>();
        var dynamicRegistry = furionApp.App.Services.GetRequiredService<FurionDynamicServiceRegistry>();

        using var package = CreatePluginPackage();
        await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var contextReference = CaptureLoadContext(runtimeHost, out var loadContext);
        var installPath = registry.Find(PluginId)!.InstallPath;

        var initiator = tracker.Register(PluginId, new DefaultHttpContext());
        accessor.HttpContext = CreateInitiatorContext(initiator.Id);
        try
        {
            _ = await registry.DisableAsync(PluginId, null, cancellationToken);
            await Assert.That(runtimeHost.GetAssembly(PluginId)).IsNull();
            await Assert.That(File.Exists(Path.Combine(installPath, "disposed.txt"))).IsFalse()
                .Because("the entry of a plugin that deactivates its own request must not be disposed while that request is still running.");
        }
        finally
        {
            accessor.HttpContext = null;
            tracker.Release(PluginId, initiator);
        }

        var deadline = Environment.TickCount64 + 10_000;
        while (!File.Exists(Path.Combine(installPath, "disposed.txt")) && Environment.TickCount64 < deadline)
        {
            await Task.Delay(20, cancellationToken);
        }

        await registry.DrainReclamationsAsync(PluginId, cancellationToken);
        await PluginResidueAssertions.AssertCollectedAsync(loadContext,
            "The load context of a plugin that deactivated its own request was not reclaimed after that request completed.", cancellationToken);

        await Assert.That(File.Exists(Path.Combine(installPath, "disposed.txt"))).IsTrue()
            .Because("after the initiating request completes, the deferred release must dispose the plugin entry instead of abandoning it.");
        await Assert.That(File.Exists(Path.Combine(installPath, "sequence-marker.txt"))).IsTrue()
            .Because("the deferred release must run the normal resource release pipeline.");
        await Assert.That(CountQuarantinedProviders(dynamicRegistry)).IsEqualTo(0)
            .Because("a deferred self-deactivation must release the quarantined plugin container once the request finishes; otherwise its plugin types pin the load context.");
        await Assert.That(registry.PendingRestarts).DoesNotContain(restart => restart.PluginId == PluginId)
            .Because("a framework-deferred self-deactivation must not be reported as a plugin pin that needs a host restart.");

        var report = await diagnoser.DiagnoseHotUnloadAsync(PluginId, contextReference, collectGarbage: false, cancellationToken);
        await Assert.That(report.Status).IsEqualTo(FurionPluginResidueStatus.Clean);
        await Assert.That(report.LoadContextReclaimed).IsTrue();
        await Assert.That(report.IsClean).IsTrue();
    }

    /// <summary>
    /// 统计动态服务注册表里仍被隔离保留的插件容器数
    /// </summary>
    /// <param name="registry">动态服务注册表</param>
    /// <returns>被隔离保留的容器数</returns>
    private static int CountQuarantinedProviders(FurionDynamicServiceRegistry registry)
    {
        var field = typeof(FurionDynamicServiceRegistry).GetField("_quarantinedProviders",
            BindingFlags.Instance | BindingFlags.NonPublic);
        return field?.GetValue(registry) is ICollection providers ? providers.Count : 0;
    }

    /// <summary>
    /// 捕获插件装载上下文强弱引用
    /// </summary>
    /// <remarks>
    /// 方法不内联，返回后不保留装载上下文强引用。
    /// </remarks>
    /// <param name="host">运行时宿主</param>
    /// <param name="loadContext">装载上下文普通弱引用</param>
    /// <returns>装载上下文泛型弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<AssemblyLoadContext> CaptureLoadContext(FurionPluginRuntimeHost host, out WeakReference loadContext)
    {
        var context = AssemblyLoadContext.GetLoadContext(host.GetAssembly(PluginId)!)!;
        loadContext = new WeakReference(context);
        return new WeakReference<AssemblyLoadContext>(context);
    }

    /// <summary>
    /// 构造发起方请求上下文
    /// </summary>
    /// <param name="requestId">在飞请求序号</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateInitiatorContext(long requestId)
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata(PluginId)),
            "initiator"));
        context.Items[FurionPluginRequestTrackingMiddleware.RequestIdentityItemKey] = requestId;
        return context;
    }

    /// <summary>
    /// 构建含真实插件程序集的包
    /// </summary>
    /// <returns>包流</returns>
    private static MemoryStream CreatePluginPackage()
    {
        var manifest = new FurionPluginManifest
        {
            Id = PluginId,
            Name = PluginId + "-name",
            Version = "1.0.0",
            Entry = "Furion.TestPlugin.dll"
        };
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in new[] { "Furion.TestPlugin.dll", "Furion.TestPlugin.deps.json", "Furion.TestPlugin.Dependency.dll" })
            {
                WriteEntry(zip, file, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file)));
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 写入包条目
    /// </summary>
    /// <param name="zip">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目字节</param>
    private static void WriteEntry(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using var target = entry.Open();
        target.Write(content, 0, content.Length);
    }
}
