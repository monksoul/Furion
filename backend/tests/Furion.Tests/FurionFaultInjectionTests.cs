// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 故障注入插件端到端测试
/// </summary>
/// <remarks>
/// 每个故障插件独立打包，经真实宿主安装激活与卸载。
/// CPU 死循环插件在子进程演练，不污染测试进程。
/// 用例归入串行集合，同一时间只有一个用例占用宿主资源。
/// </remarks>
public sealed class FurionFaultInjectionTests
{
    /// <summary>
    /// 子进程演练标记的环境变量名
    /// </summary>
    private const string ChildEnvironmentVariable = "FURION_FAULT_CHILD";

    /// <summary>
    /// 子进程已运行目标用例的标记文件环境变量名
    /// </summary>
    private const string ChildMarkerEnvironmentVariable = "FURION_FAULT_CHILD_MARKER";

    /// <summary>
    /// 验证停止时抛异常的插件仍被完整卸载，异常被记录并归因，宿主继续可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallExceptionPlugin_StopThrows_IsLoggedAndUninstallCompletes(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            const string pluginId = "fault-uninstall";

            await registry.InstallAsync(FaultPackage(pluginId, "Furion.Tests.FaultInjection.UninstallException"), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await Assert.That(registry.IsInstalled(pluginId)).IsTrue();

            await registry.UninstallAsync(pluginId, null, cancellationToken);
            await Assert.That(registry.IsInstalled(pluginId)).IsFalse();

            var buffer = app.Services.GetRequiredService<FurionLogBuffer>();
            var errors = buffer.Query(LogLevel.Error, category: null, search: "failed to stop", page: 1, pageSize: 50).Items;
            await Assert.That(errors).Contains(record =>
                record.PluginId == pluginId &&
                record.ExceptionText?.Contains("Fault injection: plugin throws during stop.", StringComparison.Ordinal) == true);

            await AssertHostStillServesAsync(registry);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证后台持续抛异常的插件，异常被自身吞掉且循环可终止，宿主继续可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExceptionStormPlugin_BackgroundFaults_AreSwallowedAndLoopTerminates(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            var host = app.Services.GetRequiredService<FurionPluginRuntimeHost>();
            const string pluginId = "fault-storm";

            await registry.InstallAsync(FaultPackage(pluginId, "Furion.Tests.FaultInjection.ExceptionStorm"), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await Assert.That(registry.IsInstalled(pluginId)).IsTrue();

            var observed = await WaitForStormCountAsync(host, pluginId, minimum: 1, TimeSpan.FromSeconds(5), cancellationToken);
            await Assert.That(observed > 0).IsTrue().Because("The exception storm never threw; the background loop did not run.");

            await registry.UninstallAsync(pluginId, null, cancellationToken);
            await Assert.That(registry.IsInstalled(pluginId)).IsFalse();

            await AssertHostStillServesAsync(registry);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证插件的事件处理器抛出异常时被事件总线隔离，发布方与宿主都不受影响
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExceptionStormPlugin_EventHandlerThrows_IsIsolatedByTheBus(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            var bus = app.Services.GetRequiredService<IFurionEventBus>();
            const string pluginId = "fault-storm";

            await registry.InstallAsync(FaultPackage(pluginId, "Furion.Tests.FaultInjection.ExceptionStorm"), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            var published = bus.PublishAsync(new FurionPluginActivatedEvent("probe-plugin"), cancellationToken);
            var completed = await Task.WhenAny(published, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
            await Assert.That(completed).IsSameReferenceAs(published);
            await published;

            var statistics = bus.GetDeliveryStatistics(pluginId);
            await Assert.That(statistics.Failed >= 1).IsTrue().Because("the throwing event handler must be recorded as a failed delivery.");

            await AssertHostStillServesAsync(registry);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 在限时内读取插件内的异常计数直到达到目标
    /// </summary>
    /// <remarks>
    /// 插件程序集在独立装载上下文里，测试经反射读它的静态计数。
    /// </remarks>
    /// <param name="host">运行时宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="minimum">期望的最小计数</param>
    /// <param name="timeout">最长等待时间</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>等待结束时的实际计数</returns>
    private static async Task<int> WaitForStormCountAsync(FurionPluginRuntimeHost host, string pluginId, int minimum, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        var count = ReadStormCount(host, pluginId);
        while (count < minimum && Environment.TickCount64 < deadline)
        {
            await Task.Delay(10, cancellationToken);
            count = ReadStormCount(host, pluginId);
        }

        return count;
    }

    /// <summary>
    /// 经反射读取异常风暴插件的静态异常计数
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>当前异常计数，插件程序集未装载时为 0</returns>
    private static int ReadStormCount(FurionPluginRuntimeHost host, string pluginId)
    {
        var assembly = host.GetAssembly(pluginId);
        if (assembly is null)
        {
            return 0;
        }

        var type = assembly.GetType("Furion.Tests.FaultInjection.ExceptionStorm.ExceptionStormPlugin");
        var property = type?.GetProperty("ExceptionCount", BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic);
        return property is null ? 0 : (int)property.GetValue(null)!;
    }

    /// <summary>
    /// 验证不可中断的 CPU 死循环插件激活超时失败，宿主进程仍能正常关停退出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InfiniteLoopPlugin_CpuSpin_StartupTimesOutAndHostProcessExits(CancellationToken cancellationToken)
    {
        if (Environment.GetEnvironmentVariable(ChildEnvironmentVariable) == "1")
        {
            RecordChildRan();
            await RunInfiniteLoopInChildAsync(cancellationToken);
            return;
        }

        var dllPath = typeof(FurionFaultInjectionTests).Assembly.Location;
        var filter = "/*/Furion.Tests/FurionFaultInjectionTests/InfiniteLoopPlugin_CpuSpin_StartupTimesOutAndHostProcessExits";
        var markerDirectory = TestHelpers.CreateTempDirectory();
        var markerPath = Path.Combine(markerDirectory, "child-ran.marker");
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = AppContext.BaseDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add(dllPath);
            startInfo.ArgumentList.Add("--treenode-filter");
            startInfo.ArgumentList.Add(filter);
            startInfo.Environment[ChildEnvironmentVariable] = "1";
            startInfo.Environment[ChildMarkerEnvironmentVariable] = markerPath;

            using var child = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start child test process.");
            var output = new StringBuilder();
            child.OutputDataReceived += (_, eventArgs) => { if (eventArgs.Data is not null) { output.AppendLine(eventArgs.Data); } };
            child.ErrorDataReceived += (_, eventArgs) => { if (eventArgs.Data is not null) { output.AppendLine(eventArgs.Data); } };
            child.BeginOutputReadLine();
            child.BeginErrorReadLine();

            var exited = child.WaitForExit(120000);
            if (!exited)
            {
                child.Kill(entireProcessTree: true);
            }

            await Assert.That(exited).IsTrue();
            await Assert.That(File.Exists(markerPath)).IsTrue();
            await Assert.That(child.ExitCode).IsEqualTo(0);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(markerDirectory);
        }
    }

    /// <summary>
    /// 写入子进程已运行目标用例的标记文件
    /// </summary>
    private static void RecordChildRan()
    {
        var marker = Environment.GetEnvironmentVariable(ChildMarkerEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(marker))
        {
            File.WriteAllText(marker, "ran");
        }
    }

    /// <summary>
    /// 子进程内演练死循环插件激活超时与宿主关停
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task RunInfiniteLoopInChildAsync(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            const string pluginId = "fault-loop";

            var records = await registry.InstallAsync(FaultPackage(pluginId, "Furion.Tests.FaultInjection.InfiniteLoop"), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            var record = (await Assert.That(records).HasSingleItem())!;
            await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);

            var buffer = app.Services.GetRequiredService<FurionLogBuffer>();
            var errors = buffer.Query(LogLevel.Error, category: null, search: "Failed to activate", page: 1, pageSize: 50).Items;
            await Assert.That(errors).Contains(entry =>
                entry.PluginId == pluginId &&
                (entry.ExceptionText?.Contains("watchdog timeout", StringComparison.OrdinalIgnoreCase) == true ||
                 entry.Message.Contains("watchdog timeout", StringComparison.OrdinalIgnoreCase)));

            using var shutdownCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await app.StopBoundedAsync(cancellationToken: shutdownCancellation.Token);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 断言宿主在故障插件处理后仍能安装插件
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertHostStillServesAsync(IFurionPluginRegistry registry, CancellationToken cancellationToken = default)
    {
        var probeManifest = new FurionPluginManifest
        {
            Id = "host-probe",
            Name = "host-probe",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await registry.InstallAsync(TestHelpers.PackageWithManifest(probeManifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(registry.IsInstalled("host-probe")).IsTrue();
    }

    /// <summary>
    /// 启动真实宿主并把插件启动与停止超时设为 3 秒
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 宿主</returns>
    private static async Task<WebApplication> StartHostAsync(string contentRoot, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.AddFurion(options =>
        {
            options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(3);
            options.PluginHost.ShutdownTimeout = TimeSpan.FromSeconds(3);
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
        });
        var app = builder.Build();
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return app;
    }

    /// <summary>
    /// 把单个故障插件程序集与清单打成插件包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assemblyName">故障插件程序集名</param>
    /// <returns>插件包流</returns>
    private static MemoryStream FaultPackage(string pluginId, string assemblyName)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Entry = assemblyName + ".dll"
        };
        var dllBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, assemblyName + ".dll"));

        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifestEntry = archive.CreateEntry(FurionDefaults.ManifestFileName);
            using (var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false)))
            {
                writer.Write(JsonSerializer.Serialize(manifest));
            }

            var assemblyEntry = archive.CreateEntry(assemblyName + ".dll");
            using (var entryStream = assemblyEntry.Open())
            {
                entryStream.Write(dllBytes, 0, dllBytes.Length);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
