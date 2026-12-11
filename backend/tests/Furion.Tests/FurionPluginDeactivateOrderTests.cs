// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件退役顺序测试
/// </summary>
/// <remarks>
/// 停插件之前必须先摘掉它的路由，停止期间不得进入插件代码。
/// 用例借夹具插件的停止门把停止阶段停在半途，再从外部探测它的端点。
/// </remarks>
public sealed class FurionPluginDeactivateOrderTests
{
    /// <summary>
    /// 夹具插件程序集名
    /// </summary>
    private const string EntryAssembly = "Furion.TestPlugin.dll";

    /// <summary>
    /// 插件包内与入口程序集一起打包的文件名
    /// </summary>
    private static readonly string[] s_bundleFiles =
    [
        EntryAssembly,
        "Furion.TestPlugin.deps.json",
        "Furion.TestPlugin.Dependency.dll"
    ];

    /// <summary>
    /// 停止阶段不得再进入插件端点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_WhilePluginStopping_RoutesAreAlreadyClosed(CancellationToken cancellationToken)
    {
        var gate = TestHelpers.CreateTempDirectory();
        Environment.SetEnvironmentVariable("FURION_TESTPLUGIN_STOP_GATE", gate);
        try
        {
            var pluginId = "deactivate-order";
            using var app = TestHelpers.CreateApp();
            await app.StartAsync(cancellationToken: cancellationToken);
            using var package = CreatePackage(pluginId);
            await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            using var http = new HttpClient { BaseAddress = new(app.App.Urls.First()) };
            await Assert.That((int)(await http.GetAsync($"/furion/{pluginId}/furion-test-hello", cancellationToken)).StatusCode).IsEqualTo(200);

            var disabling = app.Registry.DisableAsync(pluginId, cancellationToken: cancellationToken);
            await Assert.That(await WaitForFileAsync(Path.Combine(gate, "entered-stop.txt"), TimeSpan.FromSeconds(30), cancellationToken)).IsTrue().Because("the fixture plugin never entered its gated stop phase");

            using var duringStop = await http.GetAsync($"/furion/{pluginId}/furion-test-hello", cancellationToken);
            File.WriteAllText(Path.Combine(gate, "release-stop"), "release");
            await disabling.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That((int)duringStop.StatusCode).IsEqualTo(404);
            await Assert.That(app.Registry.Find(pluginId)!.State).IsEqualTo(FurionPluginState.Disabled);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FURION_TESTPLUGIN_STOP_GATE", null);
            TestHelpers.TryDeleteDirectory(gate);
        }
    }

    /// <summary>
    /// 插件入口与资源必须先于插件容器释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_DisposesEntryBeforePluginContainer(CancellationToken cancellationToken)
    {
        var pluginId = "deactivate-container-order";
        using var app = TestHelpers.CreateApp();
        await app.StartAsync(cancellationToken: cancellationToken);
        using var package = CreatePackage(pluginId);
        await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await app.Registry.DisableAsync(pluginId, cancellationToken: cancellationToken);

        var record = app.Registry.Find(pluginId);
        await Assert.That(record).IsNotNull();
        var sequencePath = Path.Combine(record.InstallPath, "sequence-marker.txt");
        var sequence = await File.ReadAllTextAsync(sequencePath, cancellationToken);
        var container = sequence.IndexOf("container;", StringComparison.Ordinal);
        var entry = sequence.IndexOf("entry;", StringComparison.Ordinal);
        var resource = sequence.IndexOf("resource;", StringComparison.Ordinal);
        var module = sequence.IndexOf("module;", StringComparison.Ordinal);

        await Assert.That(entry >= 0 && resource >= 0 && module >= 0 && container >= 0).IsTrue().Because($"unexpected release sequence: {sequence}");
        await Assert.That(container > entry).IsTrue().Because($"the plugin container was released before the entry: {sequence}");
        await Assert.That(container > resource).IsTrue().Because($"the plugin container was released before its resources: {sequence}");
        await Assert.That(container > module).IsTrue().Because($"the plugin container was released before its modules: {sequence}");
    }

    /// <summary>
    /// 限时等待标记文件出现
    /// </summary>
    /// <param name="path">标记文件路径</param>
    /// <param name="timeout">等待上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文件出现过返回真</returns>
    private static async Task<bool> WaitForFileAsync(string path, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (!File.Exists(path) && Environment.TickCount64 < deadline)
        {
            await Task.Delay(20, cancellationToken);
        }

        return File.Exists(path);
    }

    /// <summary>
    /// 用真实插件程序集打出插件包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>包流</returns>
    private static MemoryStream CreatePackage(string pluginId)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Entry = EntryAssembly
        };
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in s_bundleFiles)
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

    /// <summary>
    /// 验证停止超时保留的降级运行时在宿主停止时释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_StopTimesOut_DegradedRuntimeReleasedOnHostStop(CancellationToken cancellationToken)
    {
        var gate = TestHelpers.CreateTempDirectory();
        Environment.SetEnvironmentVariable("FURION_TESTPLUGIN_STOP_GATE", gate);
        try
        {
            var pluginId = "degraded-release";
            using var app = TestHelpers.CreateApp(configure: options =>
                options.PluginHost = new FurionPluginHostOptions { ShutdownTimeout = TimeSpan.FromMilliseconds(200), PackageTrustPolicy = FurionPackageTrustPolicy.Warn });
            await app.StartAsync(cancellationToken: cancellationToken);
            using var package = CreatePackage(pluginId);
            await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var disabling = app.Registry.DisableAsync(pluginId, cancellationToken: cancellationToken);
            await Assert.That(await WaitForFileAsync(Path.Combine(gate, "entered-stop.txt"), TimeSpan.FromSeconds(30), cancellationToken)).IsTrue()
                .Because("the fixture plugin never entered its gated stop phase");
            await disabling.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(app.RuntimeHost.DegradedRuntimeCount).IsEqualTo(1)
                .Because("a timed-out stop must retain the runtime for shutdown release instead of dropping it");

            var installPath = app.Registry.Find(pluginId)!.InstallPath;
            File.WriteAllText(Path.Combine(gate, "release-stop"), "release");
            await Assert.That(await WaitForFileAsync(Path.Combine(installPath, "stopped.txt"), TimeSpan.FromSeconds(30), cancellationToken)).IsTrue();
            await app.App.StopAsync(cancellationToken);

            await Assert.That(File.Exists(Path.Combine(installPath, "disposed.txt"))).IsTrue()
                .Because("the host stop callback must dispose the retained entry and resources");
            await Assert.That(app.RuntimeHost.DegradedRuntimeCount).IsEqualTo(0);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FURION_TESTPLUGIN_STOP_GATE", null);
            TestHelpers.TryDeleteDirectory(gate);
        }
    }
}
