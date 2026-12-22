// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime.ExternalProcess;
using System.Net;

namespace Furion.Tests;

/// <summary>
/// 进程型插件激活临界区收尾的测试
/// </summary>
/// <remarks>
/// 子进程已启动但健康检查通过前取消时，激活收尾终止整树并从登记表摘除。
/// 用例归入串行集合，同一时间只有一个用例占用宿主资源。
/// </remarks>
public sealed class FurionExternalProcessActivationTests
{
    /// <summary>
    /// 验证健康探测取消时激活收尾终止子进程并摘除登记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ProbeCancelledBeforeCommit_KillsChildAndRemovesEntry(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("cancel-probe", Process(initialDelay: 5, startupTimeout: 15));
        using var cts = new CancellationTokenSource();

        var activate = host.ActivateAsync(record, cts.Token);
        cts.CancelAfter(TimeSpan.FromMilliseconds(300));

        await Assert.That(() => activate).Throws<OperationCanceledException>();

        await TestWait.WaitUntilAsync(() => !host.IsRunning("cancel-probe"), TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(host.IsRunning("cancel-probe")).IsFalse();
    }

    /// <summary>
    /// 验证清单覆盖通道令牌时子进程仍用宿主令牌鉴权
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ManifestTokenOverride_UsesHostToken(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("env-guard", Process(env: new Dictionary<string, string> { ["FURION_PLUGIN_TOKEN"] = "attacker-token" }));
        await host.ActivateAsync(record, cancellationToken);

        await Assert.That(host.TryGetProxyTarget("env-guard", out var port, out var channelToken)).IsTrue();
        using var http = new HttpClient();

        using var accepted = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/");
        accepted.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, channelToken!);
        using var acceptedResponse = await http.SendAsync(accepted, cancellationToken);
        await Assert.That(acceptedResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var rejected = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/");
        rejected.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, "attacker-token");
        using var rejectedResponse = await http.SendAsync(rejected, cancellationToken);
        await Assert.That(rejectedResponse.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        await host.DeactivateAsync(record, cancellationToken);
    }

    /// <summary>
    /// 构造进程型插件宿主
    /// </summary>
    /// <returns>进程型插件宿主</returns>
    private static FurionExternalProcessHost CreateHost() =>
        new(new FakeEnvironment(), new FurionOptions(), new RecordingLoggerFactory(), NullLogger<FurionExternalProcessHost>.Instance, new FurionProcessRuntimeObservation(new FurionProcessIoProbe()), eventBus: null, timeProvider: null);

    /// <summary>
    /// 构造插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="process">外部进程</param>
    private static FurionPluginRecord Record(string pluginId, FurionPluginProcess process) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest { Id = pluginId, Name = "演示", Version = "1.0.0", Process = process },
        State = FurionPluginState.Enabled,
        InstallPath = Path.Combine(AppContext.BaseDirectory, "external-demo"),
        InstalledAtUtc = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 构造进程声明
    /// </summary>
    /// <param name="initialDelay">初始延迟，默认 0 秒</param>
    /// <param name="startupTimeout">启动超时，默认 15 秒</param>
    /// <param name="env">环境变量，默认空</param>
    private static FurionPluginProcess Process(int initialDelay = 0, int startupTimeout = 15, IReadOnlyDictionary<string, string>? env = null) => new()
    {
        Command = ["dotnet", "Furion.ExternalProcessDemo.dll"],
        Arguments = [],
        EnvironmentVariables = env,
        StartupTimeoutSeconds = startupTimeout,
        ShutdownTimeoutSeconds = 10,
        OutputBytesLimit = 1024 * 1024,
        Health = new FurionPluginProcessHealth { Path = "/furion-healthz", Port = "MAIN_PORT", InitialDelaySeconds = initialDelay, IntervalSeconds = 1 },
        Ports = [new FurionPluginProcessPort { Name = "MAIN_PORT" }],
        Events = []
    };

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
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "furion-external-activation-tests-" + Guid.NewGuid().ToString("N"));

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Testing";
    }

    /// <summary>
    /// 空日志工厂
    /// </summary>
    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => NullLogger.Instance;

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
