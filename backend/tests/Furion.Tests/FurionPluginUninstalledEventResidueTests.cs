// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件卸载事件不交出程序集句柄的残留测试
/// </summary>
/// <remarks>
/// 用例留存卸载事件对象，断言装载上下文仍可回收。
/// 事件负载只包含程序集简单名与版本字符串。
/// </remarks>
public sealed class FurionPluginUninstalledEventResidueTests
{
    /// <summary>
    /// 被测插件标识
    /// </summary>
    private const string PluginId = "uninstalled-event-residue-plugin";

    /// <summary>
    /// 订阅者留存下来的卸载事件对象
    /// </summary>
    private static FurionPluginUninstalledEvent? s_retained;

    /// <summary>
    /// 验证订阅者留存卸载事件对象不会拿到程序集引用且装载上下文仍可回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SubscriberRetainingAssembly_IsNotGivenAssemblyReference(CancellationToken cancellationToken)
    {
        using var furionApp = TestHelpers.CreateApp(configure: static options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(2);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(2);
            options.PluginHost.UnloadTimeout = TimeSpan.FromSeconds(15);
            options.PluginHost.UnloadPollInterval = TimeSpan.FromMilliseconds(50);
        });
        var registry = furionApp.Registry;
        var runtimeHost = furionApp.RuntimeHost;
        var bus = furionApp.App.Services.GetRequiredService<IFurionEventBus>();
        s_retained = null;
        try
        {
            using var subscription = bus.Subscribe<FurionPluginUninstalledEvent>((@event, _) =>
            {
                s_retained = @event;
                return Task.CompletedTask;
            }, "uninstalled-event-residue-tests");

            using var package = CreatePluginPackage();
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var assemblyName = runtimeHost.GetAssembly(PluginId)!.GetName();
            var expectedName = assemblyName.Name;
            var expectedVersion = assemblyName.Version?.ToString();
            var loadContext = CaptureLoadContext(runtimeHost);

            await registry.UninstallAsync(PluginId, null, cancellationToken);
            await registry.DrainReclamationsAsync(PluginId, cancellationToken);
            await PluginResidueAssertions.AssertCollectedAsync(loadContext,
                "A subscriber retaining the uninstalled event object kept the plugin load context alive.", cancellationToken);

            var retained = (await Assert.That(s_retained).IsNotNull())!;
            await Assert.That(typeof(FurionPluginUninstalledEvent).GetProperty("Assembly", BindingFlags.Public | BindingFlags.Instance)).IsNull()
                .Because("the uninstalled event payload must not hand out the plugin Assembly, otherwise retaining the event object pins the load context.");
            await Assert.That(retained.PluginId).IsEqualTo(PluginId);
            await Assert.That(retained.AssemblyName).IsEqualTo(expectedName);
            await Assert.That(retained.AssemblyVersion).IsEqualTo(expectedVersion);
        }
        finally
        {
            s_retained = null;
        }
    }

    /// <summary>
    /// 捕获插件装载上下文弱引用
    /// </summary>
    /// <remarks>
    /// 方法不内联，返回后不保留装载上下文强引用。
    /// </remarks>
    /// <param name="host">运行时宿主</param>
    /// <returns>被卸载插件的装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CaptureLoadContext(FurionPluginRuntimeHost host) =>
        new(AssemblyLoadContext.GetLoadContext(host.GetAssembly(PluginId)!)!);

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
