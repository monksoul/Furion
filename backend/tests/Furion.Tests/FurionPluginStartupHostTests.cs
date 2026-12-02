// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 插件启动宿主测试
/// </summary>
/// <remarks>
/// 启动宿主在进程启动时激活上次启用的插件，停机时反序停用。
/// 启动横幅指进程启动时打印的插件激活摘要。
/// 覆盖启动、停止、横幅计数与随宿主分发安装的顺序。
/// </remarks>
public sealed class FurionPluginStartupHostTests
{
    /// <summary>
    /// 验证空注册中心抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullRegistry_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionPluginStartupHost(null!, NullLogger<FurionPluginStartupHost>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("registry");
    }

    /// <summary>
    /// 验证空日志记录器抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullLogger_ThrowsArgumentNullException()
    {
        using var testContext = new RegistryTestContext();
        var exception = (await Assert.That(() => new FurionPluginStartupHost(testContext.Registry, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证启动激活持久化插件并清空待重启、停止逆序停用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartStop_ActivatesAndShutsDownPersistedPlugins(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            IFurionPluginRegistry registry;
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await testContext.InstallAsync(TestHelpers.Manifest("a"));
                await testContext.InstallAsync(TestHelpers.Manifest("b"));
            }

            var secondContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment));
            registry = secondContext.Registry;
            var startupHost = new FurionPluginStartupHost(registry, NullLogger<FurionPluginStartupHost>.Instance);
            await startupHost.StartAsync(cancellationToken);
            await Assert.That(secondContext.Host.Activated).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
            await Assert.That(registry.PendingRestarts).IsEmpty();
            secondContext.Host.AssemblyResolver = _ => typeof(FurionPluginStartupHostTests).Assembly;
            await startupHost.StopAsync(cancellationToken);
            await Assert.That(secondContext.Host.Deactivated).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证随宿主分发安装的插件并入横幅计数与逐插件激活明细
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_BundledInstallerThenBannerHost_BannerCountsInstalledPlugins(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "aaa.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("aaa")).ToArray(), cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "bbb.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("bbb")).ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext();
            var state = new FurionStartupBannerState();
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);
            var logger = new BannerLogger(testContext.Registry);
            var startupHost = new FurionPluginStartupHost(testContext.Registry, NullLogger<FurionPluginStartupHost>.Instance, bannerState: state);
            var lifetime = new TestLifetime();
            var bannerHost = new FurionStartupBannerHost(testContext.Registry, logger, new TestHelpers.FakeEnvironment(testContext.TempDirectory), testContext.Options, state, new FurionProductionSafetyFacts(), lifetime);

            await startupHost.StartAsync(cancellationToken);
            await installer.StartAsync(cancellationToken);
            await bannerHost.StartAsync(cancellationToken);
            lifetime.Start();

            var banner = (await Assert.That(logger.Messages.Where(static message => message.Contains(" ready", StringComparison.Ordinal))).HasSingleItem())!;
            await Assert.That(banner).Contains("2 activated");
            await Assert.That(banner).Contains("2 installed");
            await Assert.That(banner).Contains("0 failed");
            var details = logger.Messages.Where(static message => message.Contains("activated from", StringComparison.Ordinal)).ToArray();
            await Assert.That(details).Count().IsEqualTo(2);
            await Assert.That(details.Any(static message => message.Contains("aaa", StringComparison.Ordinal))).IsTrue();
            await Assert.That(details.Any(static message => message.Contains("bbb", StringComparison.Ordinal))).IsTrue();
            await Assert.That(logger.RunningAtBanner.Select(static record => record.PluginId).Order(StringComparer.Ordinal)).IsEquivalentTo(["aaa", "bbb"], CollectionOrdering.Matching);
            await Assert.That(logger.RunningAtBanner).All(record => record.State == FurionPluginState.Enabled);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证随宿主分发安装后待激活插件不重复激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_BundledInstaller_ThenActivatePending_DoesNotReactivate(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "aaa.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("aaa")).ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext();
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);
            var startupHost = new FurionPluginStartupHost(testContext.Registry, NullLogger<FurionPluginStartupHost>.Instance);

            await startupHost.StartAsync(cancellationToken);
            await installer.StartAsync(cancellationToken);
            testContext.Host.AssemblyResolver = _ => typeof(FurionPluginStartupHostTests).Assembly;
            var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
            await lifecycle.ActivatePendingAsync(cancellationToken);

            await Assert.That(testContext.Host.Activated).IsEquivalentTo(["aaa"], CollectionOrdering.Matching);
            await Assert.That((await Assert.That(testContext.Registry.Running).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证启动时应用待重启升级后立刻清扫上一次进程留下的升级备份
    /// </summary>
    /// <remarks>
    /// 备份清单版本与已安装版本一致时当场删除，不等到周期清扫。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_AfterApplyingPendingUpgrade_SweepsLeftoverBackup(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var backupRoot = Path.Combine(testContext.TempDirectory, testContext.Options.PluginHost.InstallDirectory, ".backup");
        var backup = Path.Combine(backupRoot, "demo." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        await File.WriteAllTextAsync(Path.Combine(backup, "Furion.TestPlugin.dll"), "locked", cancellationToken);
        File.Copy(Path.Combine(testContext.Registry.Find("demo")!.InstallPath, "furion-plugin.json"), Path.Combine(backup, "furion-plugin.json"));
        testContext.Ledger.RegisterRestart("demo", "1.0.0", FurionDefaults.PendingRestartReasonUpgrade);

        var startupHost = new FurionPluginStartupHost(testContext.Registry, NullLogger<FurionPluginStartupHost>.Instance);
        await startupHost.StartAsync(cancellationToken);

        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
        await Assert.That(Directory.Exists(backup)).IsFalse().Because("A backup kept only for a pending upgrade must be swept right after that upgrade is applied at startup.");
    }

    /// <summary>
    /// 验证重启时旧实例退出后补清扫启动阶段被占用的升级备份
    /// </summary>
    /// <remarks>
    /// 旧实例仍持有文件映射时启动清扫跳过。
    /// 旧实例退出后补清扫，备份当场删除。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_RestartParentExits_SweepsBackupSkippedAtStartup(CancellationToken cancellationToken)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "ping -n 3 127.0.0.1 > nul" }, UseShellExecute = false, CreateNoWindow = true }
            : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", "sleep 2" }, UseShellExecute = false, CreateNoWindow = true };
        using var parent = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the parent process stand-in.");
        var directory = TestHelpers.CreateTempDirectory();
        Environment.SetEnvironmentVariable(FurionHostLifecycle.RestartParentProcessIdEnvironmentVariable, parent.Id.ToString(CultureInfo.InvariantCulture));
        try
        {
            using var testContext = new RegistryTestContext(tempDirectory: directory);
            var startupHost = new FurionPluginStartupHost(testContext.Registry, NullLogger<FurionPluginStartupHost>.Instance);
            await startupHost.StartAsync(cancellationToken);

            var backupRoot = Path.Combine(directory, testContext.Options.PluginHost.InstallDirectory, ".backup");
            var backup = Path.Combine(backupRoot, "demo." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backup);
            await File.WriteAllTextAsync(Path.Combine(backup, "Furion.TestPlugin.dll"), "locked", cancellationToken);
            await testContext.InstallAsync(TestHelpers.Manifest("demo"));
            File.Copy(Path.Combine(testContext.Registry.Find("demo")!.InstallPath, "furion-plugin.json"), Path.Combine(backup, "furion-plugin.json"));

            await parent.WaitForExitAsync(cancellationToken);

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
            while (Directory.Exists(backup) && DateTime.UtcNow < deadline)
            {
                await Task.Delay(100, cancellationToken);
            }

            await Assert.That(Directory.Exists(backup)).IsFalse().Because("The residue sweep scheduled after the old instance exits must delete the backup skipped at startup.");
        }
        finally
        {
            Environment.SetEnvironmentVariable(FurionHostLifecycle.RestartParentProcessIdEnvironmentVariable, null);
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 捕获插件激活日志并记录横幅时点运行中插件的记录器
    /// </summary>
    /// <remarks>
    /// 只收含 <c>activated</c> 的日志。
    /// 收横幅时记录注册中心当前运行中的插件。
    /// </remarks>
    private sealed class BannerLogger : ILogger<FurionStartupBannerHost>
    {
        /// <summary>
        /// 插件注册中心
        /// </summary>
        private readonly IFurionPluginRegistry _registry;

        /// <summary>
        /// 初始化测试记录器
        /// </summary>
        /// <param name="registry">插件注册中心</param>
        public BannerLogger(IFurionPluginRegistry registry) => _registry = registry;

        /// <summary>
        /// 捕获到的插件激活日志
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <summary>
        /// 横幅时点的运行中插件快照
        /// </summary>
        public List<FurionPluginRecord> RunningAtBanner { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (!message.Contains("activated", StringComparison.Ordinal))
            {
                return;
            }

            Messages.Add(message);
            if (message.Contains(" ready", StringComparison.Ordinal))
            {
                RunningAtBanner.AddRange(_registry.Running);
            }
        }
    }

    /// <summary>
    /// 可手动触发的宿主生命周期替身
    /// </summary>
    private sealed class TestLifetime : IHostApplicationLifetime
    {
        /// <summary>
        /// 应用启动信号的取消源
        /// </summary>
        private readonly CancellationTokenSource _started = new();

        /// <inheritdoc />
        public CancellationToken ApplicationStarted => _started.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => CancellationToken.None;

        /// <summary>
        /// 触发应用启动信号
        /// </summary>
        public void Start() => _started.Cancel();

        /// <inheritdoc />
        public void StopApplication()
        {
        }
    }
}
