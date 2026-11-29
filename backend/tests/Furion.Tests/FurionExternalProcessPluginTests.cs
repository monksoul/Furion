// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;
using Furion.Web.Pipeline;
using System.IO.Compression;
using System.Net;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 进程型插件注册中心端到端测试
/// </summary>
/// <remarks>
/// 走真实注册中心的安装、激活、禁用、卸载与关停路径。
/// 用真实子进程验证外部进程插件的生命周期与状态收尾。
/// 用例归入串行集合，同一时间只有一个用例占用宿主资源。
/// </remarks>
public sealed class FurionExternalProcessPluginTests
{
    /// <summary>
    /// 验证进程代理只把 WebSocket upgrade 识别为不支持能力
    /// </summary>
    [Test]
    public async Task IsWebSocketUpgrade_DistinguishesUpgradeHeaders()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Upgrade = "websocket";
        await Assert.That(FurionExternalProcessProxyMiddleware.IsWebSocketUpgrade(context.Request)).IsTrue();

        context.Request.Headers.Upgrade = "h2c";
        await Assert.That(FurionExternalProcessProxyMiddleware.IsWebSocketUpgrade(context.Request)).IsFalse();
    }

    /// <summary>
    /// 验证子进程拒绝不带通道令牌的同机直连
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DirectPort_WithoutChannelToken_IsRejected(CancellationToken cancellationToken)
    {
        await using var testContext = new ExternalProcessContext();
        await testContext.Registry.InstallAsync(BuildPackage(ExternalManifest("e2e-demo")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(testContext.Host.TryGetProxyTarget("e2e-demo", out var port, out _)).IsTrue();

        using var client = new HttpClient();
        using var response = await client.GetAsync($"http://127.0.0.1:{port}/", cancellationToken);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// 验证安装激活、请求转发连通、禁用无残留与关停全停
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ExternalProcess_ActivatesDisablesAndShutsDown(CancellationToken cancellationToken)
    {
        await using var testContext = new ExternalProcessContext();
        var manifest = ExternalManifest("e2e-demo");

        await testContext.Registry.InstallAsync(BuildPackage(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await Assert.That(testContext.Registry.Find("e2e-demo")!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Registry.IsActive("e2e-demo")).IsTrue();
        await Assert.That(testContext.Host.TryGetProxyTarget("e2e-demo", out var port, out var channelToken)).IsTrue();
        using var direct = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/");
        direct.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, channelToken!);
        using var client = new HttpClient();
        using var response = await client.SendAsync(direct, cancellationToken);
        await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).StartsWith("demo:e2e-demo:");

        await testContext.Registry.DisableAsync("e2e-demo", cancellationToken: cancellationToken);

        await Assert.That(testContext.Registry.IsActive("e2e-demo")).IsFalse();
        await Assert.That(testContext.Host.IsRunning("e2e-demo")).IsFalse();

        await testContext.Registry.EnableAsync("e2e-demo", cancellationToken: cancellationToken);
        await Assert.That(testContext.Registry.IsActive("e2e-demo")).IsTrue();
        await testContext.Registry.ShutdownAsync(cancellationToken);
        await Assert.That(testContext.Host.IsRunning("e2e-demo")).IsFalse();
    }

    /// <summary>
    /// 验证进程意外退出收尾为 Failed 并发布失败事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ExternalProcess_ExitsUnexpectedly_MarksFailed(CancellationToken cancellationToken)
    {
        await using var testContext = new ExternalProcessContext();
        var failed = new TaskCompletionSource<FurionPluginFailedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = testContext.Bus.Subscribe<FurionPluginFailedEvent>((evt, _) =>
        {
            if (evt.PluginId == "exiter-demo")
            {
                failed.TrySetResult(evt);
            }

            return Task.CompletedTask;
        });
        var manifest = ExternalManifest("exiter-demo", args: ["--exit-after", "3000"]);

        await testContext.Registry.InstallAsync(BuildPackage(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var evt = await failed.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        await Assert.That(testContext.Registry.Find("exiter-demo")!.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(evt.Error).Contains("exited unexpectedly");
        await Assert.That(testContext.Registry.IsActive("exiter-demo")).IsFalse();
    }

    /// <summary>
    /// 验证事件桥把声明的事件推送到进程且重复投递不超上界
    /// </summary>
    /// <remarks>
    /// 未声明的事件名在投递路径同步过滤，绝不落入进程。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Events_DeclaredEvents_ArePushedAtMostOnce(CancellationToken cancellationToken)
    {
        await using var testContext = new ExternalProcessContext();
        var manifest = ExternalManifest("bridge-demo", events: ["FurionPluginInstalledEvent"]);

        await testContext.Registry.InstallAsync(BuildPackage(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(testContext.Registry.IsActive("bridge-demo")).IsTrue();
        await Assert.That(testContext.Host.TryGetProxyTarget("bridge-demo", out var port, out var channelToken)).IsTrue();

        var probes = Enumerable.Range(0, 5).Select(index => new FurionPluginInstalledEvent("probe-" + index, "1.0.0")).ToArray();
        foreach (var probe in probes)
        {
            await testContext.Bus.PublishAsync(probe, cancellationToken);
        }

        await testContext.Bus.PublishAsync(new FurionPluginFailedEvent("bridge-demo", "probe"), cancellationToken);

        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        client.DefaultRequestHeaders.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, channelToken!);
        var received = new List<JsonElement>();
        for (var attempt = 0; attempt < 50 && received.Count < 5; attempt++)
        {
            await Task.Delay(200, cancellationToken);
            using var response = await client.GetAsync("/furion-events", cancellationToken);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            received = [.. document.RootElement.EnumerateArray().Select(static element => element.Clone())];
        }

        await Assert.That(received).Count().IsEqualTo(5);
        var names = received.Select(entry => entry.GetProperty("event").GetString()).ToArray();
        await Assert.That(names).All(name => name == "FurionPluginInstalledEvent");
        var deliveredIds = received.Select(entry => entry.GetProperty("data").GetProperty("pluginId").GetString()).ToArray();
        await Assert.That(deliveredIds.Distinct(StringComparer.Ordinal)).Count().IsEqualTo(5);
        await Assert.That(deliveredIds.OrderBy(id => id, StringComparer.Ordinal)).IsEquivalentTo(probes.Select(probe => (string?)probe.PluginId).OrderBy(id => id, StringComparer.Ordinal), CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证二十个进程型插件同批安装、禁用、卸载零残留
    /// </summary>
    /// <remarks>
    /// 校验记录、进程、安装目录、数据目录。
    /// 每个 WhenAll 带限期超时。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Scale_TwentyPlugins_InstallDisableUninstall_ZeroResidue(CancellationToken cancellationToken)
    {
        await using var testContext = new ExternalProcessContext();
        const int count = 20;
        var installTimeout = TimeSpan.FromSeconds(180);
        var changeTimeout = TimeSpan.FromSeconds(60);

        var installs = Enumerable.Range(0, count).Select(index =>
        {
            var manifest = ExternalManifest($"scale-{index}");
            return testContext.Registry.InstallAsync(BuildPackage(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        });
        await Task.WhenAll(installs).WaitAsync(installTimeout, cancellationToken);
        await Assert.That(Enumerable.Range(0, count)).All(index => testContext.Registry.IsActive($"scale-{index}"));

        var disables = Enumerable.Range(0, count).Select(index => testContext.Registry.DisableAsync($"scale-{index}", cancellationToken: cancellationToken));
        await Task.WhenAll(disables).WaitAsync(changeTimeout, cancellationToken);
        await Assert.That(Enumerable.Range(0, count)).All(index => !(testContext.Host.IsRunning($"scale-{index}")));

        var uninstalls = Enumerable.Range(0, count).Select(index => testContext.Registry.UninstallAsync($"scale-{index}", new FurionUninstallOptions { RemoveData = true }, cancellationToken));
        await Task.WhenAll(uninstalls).WaitAsync(changeTimeout, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync(null, cancellationToken);

        foreach (var index in Enumerable.Range(0, count))
        {
            var pluginId = $"scale-{index}";
            await Assert.That(testContext.Registry.Find(pluginId)).IsNull();
            await Assert.That(testContext.Host.IsRunning(pluginId)).IsFalse();
            await Assert.That(Directory.Exists(Path.Combine(testContext.TempDirectory, "furion-plugins", pluginId))).IsFalse();
            await Assert.That(Directory.Exists(Path.Combine(testContext.TempDirectory, "furion-data", pluginId))).IsFalse();
        }
    }

    /// <summary>
    /// 验证进程型插件完整声明从文件清单装载后按声明激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ExternalProcess_FromFileManifest_ActivatesWithFullDeclaration(CancellationToken cancellationToken)
    {
        await using var testContext = new ExternalProcessContext();
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "external-demo", "furion-plugin.json");
        var manifest = FurionPluginManifestParser.Parse(await File.ReadAllBytesAsync(manifestPath, cancellationToken));

        await Assert.That(manifest.Id).IsEqualTo("external-demo");
        await Assert.That(manifest.Shape).IsEqualTo(FurionPluginShape.Process);
        await Assert.That(manifest.Process!.Command).IsEquivalentTo(["dotnet", "external-demo/Furion.ExternalProcessDemo.dll"], CollectionOrdering.Matching);
        await Assert.That(manifest.Process.Ports).Contains(port => port.Name == "MAIN_PORT");
        await Assert.That(manifest.Process.Ports).Contains(port => port.Name == "MY_PORT");
        await Assert.That(manifest.Process.Health!.Path).IsEqualTo("/furion-healthz");
        await Assert.That(manifest.Process.Health.Port).IsEqualTo("MAIN_PORT");
        await Assert.That(manifest.Process.Health.IntervalSeconds).IsEqualTo(2);
        await Assert.That(manifest.Process.Health.InitialDelaySeconds).IsEqualTo(1);
        await Assert.That(manifest.Process.Shutdown!.Path).IsEqualTo("/furion-shutdown");
        await Assert.That(manifest.Process.Shutdown.Method).IsEqualTo("POST");
        await Assert.That(manifest.Process.Events).IsEquivalentTo(["FurionPluginInstalledEvent"], CollectionOrdering.Matching);
        await Assert.That(manifest.Process.StartupTimeoutSeconds).IsEqualTo(30);
        await Assert.That(manifest.Process.ShutdownTimeoutSeconds).IsEqualTo(10);
        await Assert.That(manifest.Process.OutputBytesLimit).IsEqualTo(1024 * 1024);
        await Assert.That(manifest.Process.EnvironmentVariables!["MY_PORT"]).IsEqualTo("{MY_PORT}");

        await testContext.Registry.InstallAsync(BuildPackageFromFile(manifestPath), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await Assert.That(testContext.Registry.Find("external-demo")!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.TryGetProxyTarget("external-demo", out var port, out var channelToken)).IsTrue();
        using var direct = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/");
        direct.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, channelToken!);
        using var client = new HttpClient();
        using var response = await client.SendAsync(direct, cancellationToken);
        await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).StartsWith("demo:external-demo:");
    }

    /// <summary>
    /// 用文件清单字节与示例产物构建进程型插件包
    /// </summary>
    /// <param name="manifestPath">文件清单路径</param>
    /// <returns>包流</returns>
    private static MemoryStream BuildPackageFromFile(string manifestPath)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("furion-plugin.json");
            using (var output = entry.Open())
            using (var input = File.OpenRead(manifestPath))
            {
                input.CopyTo(output);
            }

            foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "external-demo")).Where(static file => !file.EndsWith("furion-plugin.json", StringComparison.Ordinal)))
            {
                var demoEntry = archive.CreateEntry("external-demo/" + Path.GetFileName(file));
                using var input = File.OpenRead(file);
                using var output = demoEntry.Open();
                input.CopyTo(output);
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 构造进程型清单
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="args">追加参数</param>
    /// <param name="events">事件桥订阅清单</param>
    private static FurionPluginManifest ExternalManifest(string pluginId, IReadOnlyList<string>? args = null, IReadOnlyList<string>? events = null) => new()
    {
        Id = pluginId,
        Name = "进程型演示",
        Version = "1.0.0",
        Shape = FurionPluginShape.Process,
        Process = new FurionPluginProcess
        {
            Command = ["dotnet", "external-demo/Furion.ExternalProcessDemo.dll"],
            Arguments = args ?? [],
            Events = events ?? [],
            Health = new FurionPluginProcessHealth { InitialDelaySeconds = 0, IntervalSeconds = 1 },
            Shutdown = new FurionPluginProcessShutdown(),
            Ports = [new FurionPluginProcessPort { Name = "MAIN_PORT" }]
        }
    };

    /// <summary>
    /// 构建带进程型示例产物的插件包
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <returns>包流</returns>
    private static MemoryStream BuildPackage(FurionPluginManifest manifest)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("furion-plugin.json");
            using (var writer = new StreamWriter(entry.Open()))
            {
                writer.Write(JsonSerializer.Serialize(manifest));
            }

            foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "external-demo")).Where(static file => !file.EndsWith("furion-plugin.json", StringComparison.Ordinal)))
            {
                var demoEntry = archive.CreateEntry("external-demo/" + Path.GetFileName(file));
                using var input = File.OpenRead(file);
                using var output = demoEntry.Open();
                input.CopyTo(output);
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 进程型插件端到端测试的自装配上下文
    /// </summary>
    /// <remarks>
    /// 进程宿主与文件系统插件存储都用真实实现。
    /// 插件记录放在进程内的存储里。
    /// 异步释放时先关注册中心，再删临时目录。
    /// </remarks>
    private sealed class ExternalProcessContext : IAsyncDisposable
    {
        /// <summary>
        /// 初始化测试上下文
        /// </summary>
        public ExternalProcessContext()
        {
            TempDirectory = TestHelpers.CreateTempDirectory();
            Environment = new TestHelpers.FakeEnvironment(TempDirectory);
            Options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            Bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            Host = new FurionExternalProcessHost(Environment, Options, NullLoggerFactory.Instance, NullLogger<FurionExternalProcessHost>.Instance, Bus);
            var services = new ServiceCollection();
            services.AddSingleton<IHostEnvironment>(Environment);
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddSingleton(Host);
            Services = services.BuildServiceProvider();
            Store = new FurionInMemoryPluginStore();
            Storage = new FurionFileSystemPluginStorage(Options, Environment);
            Ledger = new FurionPendingLedger(Options, Environment, NullLogger<FurionPendingLedger>.Instance);
            Registry = new FurionPluginRegistry(
                new FurionPluginRegistryCore(
                    Store,
                    Storage,
                    new TestHelpers.FakePluginHost(),
                    Bus,
                    Environment,
                    Options,
                    Ledger,
                    NullLogger<FurionPluginRegistry>.Instance,
                    TimeProvider: null,
                    Reclaimer: null),
                new FurionPluginRegistryIntegrations(
                    new FurionPackageSignatureProtocol(),
                    ExternalProcessHost: Host,
                    Catalog: null,
                    ResidueDiagnoser: null,
                    TrustStore: null,
                    Services: null));
        }

        /// <summary>
        /// 临时目录
        /// </summary>
        public string TempDirectory { get; }

        /// <summary>
        /// 宿主环境
        /// </summary>
        public TestHelpers.FakeEnvironment Environment { get; }

        /// <summary>
        /// 大脑配置
        /// </summary>
        public FurionOptions Options { get; }

        /// <summary>
        /// 进程型插件宿主
        /// </summary>
        public FurionExternalProcessHost Host { get; }

        /// <summary>
        /// 服务提供器
        /// </summary>
        public IServiceProvider Services { get; }

        /// <summary>
        /// 插件记录存储
        /// </summary>
        public FurionInMemoryPluginStore Store { get; }

        /// <summary>
        /// 插件文件存储
        /// </summary>
        public FurionFileSystemPluginStorage Storage { get; }

        /// <summary>
        /// 事件总线
        /// </summary>
        public FurionEventBus Bus { get; }

        /// <summary>
        /// 待重启与待清理记录
        /// </summary>
        public FurionPendingLedger Ledger { get; }

        /// <summary>
        /// 插件注册中心
        /// </summary>
        public FurionPluginRegistry Registry { get; }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            await Registry.ShutdownAsync(CancellationToken.None);
            if (Directory.Exists(TempDirectory))
            {
                Directory.Delete(TempDirectory, recursive: true);
            }
        }
    }
}
