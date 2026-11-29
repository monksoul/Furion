// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using static Furion.TestSupport.TestWait;

namespace Furion.Tests;

/// <summary>
/// 待清理清扫后台服务的测试
/// </summary>
/// <remarks>
/// 清扫按固定间隔循环，单次失败只记日志并继续。
/// 停机取消后任务正常收敛，内部取消异常照常抛出。
/// </remarks>
public sealed class FurionPendingCleanupSweeperTests
{
    /// <summary>
    /// 验证参数校验
    /// </summary>
    [Test]
    public async Task Constructor_InvalidArguments_Throw()
    {
        using var testContext = new RegistryTestContext();

        var options = new FurionOptions();

        var exception = (await Assert.That(() => new FurionPendingCleanupSweeper(null!, NullLogger<FurionPendingCleanupSweeper>.Instance, options)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("registry");
        var exception2 = (await Assert.That(() => new FurionPendingCleanupSweeper(testContext.Registry, null!, options)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("logger");
        var exception3 = (await Assert.That(() => new FurionPendingCleanupSweeper(testContext.Registry, NullLogger<FurionPendingCleanupSweeper>.Instance, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("options");
        var exception4 = (await Assert.That(() => new FurionPendingCleanupSweeper(testContext.Registry, NullLogger<FurionPendingCleanupSweeper>.Instance, options, TimeSpan.Zero)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("interval");
    }

    /// <summary>
    /// 验证清扫成功后循环继续并在取消时退出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExecuteAsync_SuccessfulSweep_ExitsOnCancellation(CancellationToken cancellationToken)
    {
        var registry = new FakeSweepRegistry();
        var sweeper = new FurionPendingCleanupSweeper(registry, NullLogger<FurionPendingCleanupSweeper>.Instance, new FurionOptions(), TimeSpan.FromMilliseconds(50));
        using var cts = new CancellationTokenSource();

        var run = sweeper.StartAsync(cts.Token);
        await WaitUntilAsync(() => registry.Sweeps >= 1, TimeSpan.FromSeconds(10), cancellationToken);
        cts.Cancel();
        await run;

        await Assert.That(registry.Sweeps >= 1).IsTrue();
    }

    /// <summary>
    /// 验证清扫失败被记录并继续循环
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExecuteAsync_FailingSweep_LogsAndContinues(CancellationToken cancellationToken)
    {
        var registry = new FakeSweepRegistry { Error = new InvalidOperationException("boom") };
        var sweeper = new FurionPendingCleanupSweeper(registry, NullLogger<FurionPendingCleanupSweeper>.Instance, new FurionOptions(), TimeSpan.FromMilliseconds(50));
        using var cts = new CancellationTokenSource();

        var run = sweeper.StartAsync(cts.Token);
        await WaitUntilAsync(() => registry.Sweeps >= 2, TimeSpan.FromSeconds(10), cancellationToken);
        cts.Cancel();
        await run;

        await Assert.That(registry.Sweeps >= 2).IsTrue();
    }

    /// <summary>
    /// 验证停机取消按正常收敛返回且不再抛未处理取消异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExecuteAsync_HostStop_ConvergesWithoutUnhandledCancellation(CancellationToken cancellationToken)
    {
        var registry = new FakeSweepRegistry();
        var sweeper = new FurionPendingCleanupSweeper(registry, NullLogger<FurionPendingCleanupSweeper>.Instance, new FurionOptions(), TimeSpan.FromMilliseconds(50));
        using var cts = new CancellationTokenSource();

        _ = sweeper.StartAsync(cts.Token);
        await WaitUntilAsync(() => registry.Sweeps >= 1, TimeSpan.FromSeconds(10), cancellationToken);
        await cts.CancelAsync();
        await sweeper.StopAsync(cancellationToken);

        await Assert.That(sweeper.ExecuteTask).IsNotNull();
        await Assert.That(sweeper.ExecuteTask!.IsCompletedSuccessfully).IsTrue();
        await Assert.That(registry.Sweeps >= 1).IsTrue();
    }

    /// <summary>
    /// 验证清扫内部触发的取消异常在停机令牌未请求取消时正常传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExecuteAsync_CanceledSweep_PropagatesOperationCanceled(CancellationToken cancellationToken)
    {
        var registry = new FakeSweepRegistry { Error = new OperationCanceledException() };
        var sweeper = new FurionPendingCleanupSweeper(registry, NullLogger<FurionPendingCleanupSweeper>.Instance, new FurionOptions(), TimeSpan.FromMilliseconds(50));
        using var cts = new CancellationTokenSource();

        var run = sweeper.StartAsync(cts.Token);
        await WaitUntilAsync(() => registry.Sweeps >= 1, TimeSpan.FromSeconds(10), cancellationToken);
        await run;

        await Assert.That(registry.Sweeps >= 1).IsTrue();
        await Assert.That(() => sweeper.ExecuteTask!).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 可编程清扫行为的插件注册中心假件
    /// </summary>
    /// <remarks>
    /// 实现注册中心与生命周期契约，清扫调用次数累加在 Sweeps。
    /// 设置 Error 时清扫抛这个异常，验证后台清扫任务的失败处理。
    /// 其余接口返回空列表或抛 NotSupportedException。
    /// </remarks>
    private sealed class FakeSweepRegistry : IFurionPluginRegistry, IFurionPluginRegistryLifecycle
    {
        /// <summary>
        /// 清扫次数
        /// </summary>
        public int Sweeps { get; private set; }

        /// <summary>
        /// 清扫时抛出的异常
        /// </summary>
        public Exception? Error { get; set; }

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => [];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => null;

        /// <inheritdoc />
        public bool IsActive(string pluginId) => false;

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task ActivatePendingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task SweepPendingCleanupAsync(CancellationToken cancellationToken)
        {
            Sweeps++;
            if (Error is not null)
            {
                throw Error;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        IReadOnlyList<FurionPluginCleanupDeadLetter> IFurionPluginQuery.AbandonedCleanups => throw new NotSupportedException("The test registry does not expose cleanup dead letters.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetPublicPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose public prefixes.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetFrontendPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose frontend prefixes.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.UpgradeAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support upgrades.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.ReloadAsync(string pluginId, FurionReloadOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support reloads.");

        /// <inheritdoc />
        Task IFurionPluginLifecycleOperations.ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support license provisioning.");
    }
}
