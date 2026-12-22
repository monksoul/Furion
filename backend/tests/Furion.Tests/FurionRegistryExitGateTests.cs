// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;
using System.IO.Compression;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 外部进程退出信号仲裁测试
/// </summary>
/// <remarks>
/// 进程崩溃信号与卸载同刻时，卸载删除终态不被晚到的失败状态覆盖。
/// 用真实子进程验证记录在卸载后保持已删，不复活为失败态。
/// 用例归入串行集合，同一时间只有一个用例占用宿主资源。
/// </remarks>
public sealed class FurionRegistryExitGateTests
{
    /// <summary>
    /// 验证崩溃信号晚于卸载到达时不复活卸载终态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_ThenLateCrash_DoesNotResurrectRecord(CancellationToken cancellationToken)
    {
        await using var context = new ExitGateContext();
        var manifest = ExitGateManifest("exit-gate-demo", args: ["--exit-after", "2000"]);

        await context.Registry.InstallAsync(BuildPackage(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(context.Registry.IsActive("exit-gate-demo")).IsTrue();

        await context.Registry.UninstallAsync("exit-gate-demo", cancellationToken: cancellationToken);

        await TestWait.WaitUntilAsync(() => context.Registry.Find("exit-gate-demo") is null, TimeSpan.FromSeconds(15), cancellationToken);
        await TestWait.WaitUntilAsync(() => !context.Host.IsRunning("exit-gate-demo"), TimeSpan.FromSeconds(15), cancellationToken);

        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken); // furion-wait-discipline-ignore: window for the late crash signal of the fixture process, which exits 2 s after install, before asserting the removed record is not resurrected | 为何有界: 2 秒观察窗上界，注册表与宿主已在前面按 15 秒限时等到终态

        await Assert.That(context.Registry.Find("exit-gate-demo")).IsNull();
        var stored = await context.Store.LoadAsync(cancellationToken);
        await Assert.That(stored).DoesNotContain(record => record.PluginId == "exit-gate-demo");
    }

    /// <summary>
    /// 构造进程型清单
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="args">追加参数</param>
    private static FurionPluginManifest ExitGateManifest(string pluginId, IReadOnlyList<string>? args = null) => new()
    {
        Id = pluginId,
        Name = "进程型演示",
        Version = "1.0.0",
        Shape = FurionPluginShape.Process,
        Process = new FurionPluginProcess
        {
            Command = ["dotnet", "external-demo/Furion.ExternalProcessDemo.dll"],
            Arguments = args ?? [],
            Events = [],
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
    /// 退出锁测试的自装配上下文
    /// </summary>
    private sealed class ExitGateContext : IAsyncDisposable
    {
        /// <summary>
        /// 初始化退出锁测试上下文
        /// </summary>
        public ExitGateContext()
        {
            TempDirectory = TestHelpers.CreateTempDirectory();
            Environment = new TestHelpers.FakeEnvironment(TempDirectory);
            Options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
            };
            Bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            Host = new FurionExternalProcessHost(Environment, Options, NullLoggerFactory.Instance, NullLogger<FurionExternalProcessHost>.Instance, new FurionProcessRuntimeObservation(new FurionProcessIoProbe()), Bus);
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
                TestHelpers.TryDeleteDirectory(TempDirectory, wait: true);
            }
        }
    }
}
