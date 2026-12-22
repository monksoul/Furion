// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Tests;

/// <summary>
/// 进程型插件启动加固的测试
/// </summary>
/// <remarks>
/// 启动参数不继承宿主句柄，进程组确认期间让出调用线程。
/// </remarks>
public sealed class FurionExternalProcessHardeningTests
{
    /// <summary>
    /// 验证启动参数不继承任何句柄
    /// </summary>
    [Test]
    public async Task CreateStartInfo_RestrictsInheritedHandles()
    {
        var host = CreateHost();
        var process = new FurionPluginProcess
        {
            Command = ["dotnet", "Furion.ExternalProcessDemo.dll"],
            Arguments = [],
            Ports = [new FurionPluginProcessPort { Name = "MAIN_PORT" }],
            Health = new FurionPluginProcessHealth { Path = "/furion-healthz", Port = "MAIN_PORT" }
        };
        var record = new FurionPluginRecord
        {
            PluginId = "handles",
            Manifest = new FurionPluginManifest { Id = "handles", Name = "handles", Version = "1.0.0", Process = process },
            State = FurionPluginState.Enabled,
            InstallPath = AppContext.BaseDirectory,
            InstalledAtUtc = DateTimeOffset.UtcNow
        };
        var method = typeof(FurionExternalProcessHost).GetMethod("CreateStartInfo", BindingFlags.NonPublic | BindingFlags.Instance);
        await Assert.That(method).IsNotNull();

        var startInfo = (ProcessStartInfo)method!.Invoke(host, [record, process, new Dictionary<string, string>()])!;

        await Assert.That(startInfo.InheritedHandles).IsEmpty()
            .Because("a plugin process must not inherit the host process handles.");
    }

    /// <summary>
    /// 验证进程组确认不阻塞调用线程
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ProcessGroupSetup_DoesNotBlockCallerThread(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var confirmation = FurionUnixProcessLifetime.ConfirmOwnProcessGroupAsync(424242, attempts: 40, delay: TimeSpan.FromMilliseconds(200),
            tryPut: static _ => false, cancellationToken: cts.Token);
        stopwatch.Stop();

        await Assert.That(stopwatch.ElapsedMilliseconds).IsLessThan(150L)
            .Because("starting a plugin process must not block the caller thread while the process group is confirmed.");
        cts.Cancel();
        await Assert.That(async () => await confirmation).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 构造进程型插件宿主
    /// </summary>
    /// <returns>进程型插件宿主</returns>
    private static FurionExternalProcessHost CreateHost() =>
        new(new FakeEnvironment(), new FurionOptions(), NullLoggerFactory.Instance, NullLogger<FurionExternalProcessHost>.Instance, new FurionProcessRuntimeObservation(new FurionProcessIoProbe()), eventBus: null, timeProvider: null);

    /// <summary>
    /// 测试用宿主环境假实现
    /// </summary>
    private sealed class FakeEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string ApplicationName { get; set; } = "tests";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = Environments.Development;
    }
}
