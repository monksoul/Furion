// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Microsoft.Extensions.Time.Testing;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件装载上下文回收确认器的行为测试
/// </summary>
/// <remarks>
/// 文件可删时删除安装目录与数据目录并返回已移除。
/// 文件持续锁定返回超时，交给待清理清单处理。
/// 取消异常向上传播，不吞成超时。
/// </remarks>
public sealed class FurionPluginReclaimerTests
{
    /// <summary>
    /// 验证不要求删除文件时返回无需移除且不碰存储
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_EraseInstallFalse_ReturnsNothingToRemoveWithoutDeletingFiles(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: false);
        try
        {
            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: false, eraseData: false, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.NothingToRemove);
            await Assert.That(harness.Storage.DeleteCallCount).IsEqualTo(0);
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证只删数据时保留安装目录并删除数据目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_EraseInstallFalseEraseDataTrue_DeletesDataAndKeepsInstall(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: false, eraseData: true, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Removed);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsTrue();
            await Assert.That(Directory.Exists(harness.DataPath)).IsFalse();
            await Assert.That(harness.Storage.DeleteCallCount).IsEqualTo(0);
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证数据目录存在时删除成功返回真
    /// </summary>
    [Test]
    public async Task TryRemoveDataDirectory_DeletesDirectory()
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            await Assert.That(harness.Reclaimer.TryRemoveDataDirectory(harness.PluginId)).IsTrue();
            await Assert.That(Directory.Exists(harness.DataPath)).IsFalse();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证非法插件标识使数据目录删除抛参数异常
    /// </summary>
    [Test]
    public async Task TryRemoveDataDirectory_InvalidPluginId_Throws()
    {
        var harness = await Harness.CreateAsync(callDelete: false);
        try
        {
            await Assert.That(() => harness.Reclaimer.TryRemoveDataDirectory("../evil")).ThrowsExactly<ArgumentException>();
            await Assert.That(() => harness.Reclaimer.TryRemoveDataDirectory("UPPER")).ThrowsExactly<ArgumentException>();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证文件可删时返回已移除并删除安装与数据目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_FilesDeletable_ReturnsRemovedAndDeletesDirectories(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: true, eraseData: true, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Removed);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsFalse();
            await Assert.That(Directory.Exists(harness.DataPath)).IsFalse();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证只保留数据时仍删除安装目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_EraseInstallTrueEraseDataFalse_DeletesInstallAndKeepsData(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: true, eraseData: false, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Removed);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsFalse();
            await Assert.That(Directory.Exists(harness.DataPath)).IsTrue();
            await Assert.That(harness.Storage.DeleteCallCount).IsEqualTo(1);
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证全局探测节流窗口内的回收探测不会误报未回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_GlobalProbeThrottleWindow_DoesNotReportFalseNotReclaimed(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: false);
        try
        {
            await FurionPluginUnloadCollection.CollectForProbeAsync(TimeSpan.FromSeconds(5), cancellationToken: cancellationToken);
            var reference = CreateUnloadedContext("reclaim-throttle-window");

            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, reference, eraseInstall: false, eraseData: false, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.NothingToRemove)
                .Because("a folded probe inside the global throttle window must re-run an unthrottled collection instead of reporting the context as alive.");
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 创建已请求卸载的装载上下文弱引用
    /// </summary>
    /// <param name="name">装载上下文名称</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<AssemblyLoadContext> CreateUnloadedContext(string name)
    {
        var context = new AssemblyLoadContext(name, isCollectible: true);
        var reference = new WeakReference<AssemblyLoadContext>(context);
        context.Unload();
        return reference;
    }

    /// <summary>
    /// 验证文件持续锁定到上限时返回超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_FilesLockedUntilTimeout_ReturnsTimeout(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            harness.Storage.FailDeletes(int.MaxValue);

            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: true, eraseData: true, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Timeout);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsTrue();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证时间窗用尽后装载上下文仍存活时返回未回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_ContextAliveUntilTimeout_ReturnsContextNotReclaimed(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            harness.Storage.FailDeletes(int.MaxValue);
            var context = new AssemblyLoadContext("reclaim-leak", isCollectible: true);
            try
            {
                var reference = new WeakReference<AssemblyLoadContext>(context);
                var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, reference, eraseInstall: true, eraseData: true, cancellationToken);
                await harness.PumpUntilCompletedAsync(task);

                await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.ContextNotReclaimed);
                await Assert.That(harness.Reclaimer.ProbeCollectionCount).IsGreaterThanOrEqualTo(2)
                    .Because("an alive context must be probed again before the reclaim window expires; the exact number of probes depends on scheduling, the contract is that probing continues");
            }
            finally
            {
                context.Unload();
            }
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证重试至文件释放后返回已移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reclaim_LockReleasedAfterRetries_ReturnsRemoved(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            harness.Storage.FailDeletes(3);

            var task = harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: true, eraseData: true, cancellationToken);
            await harness.PumpOnceAsync();
            await Assert.That(task).IsNotCompleted();
            await Assert.That(harness.Storage.DeleteCallCount >= 1).IsTrue();

            await harness.PumpUntilCompletedAsync(task);
            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Removed);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsFalse();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证立即删除安装与数据目录并返回已移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReclaimImmediately_FilesDeletable_ReturnsRemovedWithoutWaiting(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            var outcome = await harness.Reclaimer.ReclaimImmediatelyAsync(harness.PluginId, eraseData: true, cancellationToken);

            await Assert.That(outcome).IsEqualTo(FurionReclamationOutcome.Removed);
            await Assert.That(harness.Storage.DeleteCallCount).IsEqualTo(1);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsFalse();
            await Assert.That(Directory.Exists(harness.DataPath)).IsFalse();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证立即删除锁定到上限时返回超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReclaimImmediately_FilesLocked_ReturnsTimeout(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            harness.Storage.FailDeletes(int.MaxValue);

            var task = harness.Reclaimer.ReclaimImmediatelyAsync(harness.PluginId, eraseData: true, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Timeout);
            await Assert.That(harness.Storage.DeleteCallCount).IsEqualTo(5);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsTrue();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证立即删除对瞬时占用重试后返回已移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReclaimImmediately_LockReleasedAfterFewTries_ReturnsRemoved(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            harness.Storage.FailDeletes(2);

            var task = harness.Reclaimer.ReclaimImmediatelyAsync(harness.PluginId, eraseData: true, cancellationToken);
            await harness.PumpUntilCompletedAsync(task);

            await Assert.That(await task).IsEqualTo(FurionReclamationOutcome.Removed);
            await Assert.That(harness.Storage.DeleteCallCount).IsEqualTo(3);
            await Assert.That(Directory.Exists(harness.InstallPath)).IsFalse();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证立即删除遇取消异常时向上传播，不吞成超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReclaimImmediately_DeleteCanceled_PropagatesOperationCanceled(CancellationToken cancellationToken)
    {
        var harness = await Harness.CreateAsync(callDelete: true);
        try
        {
            var throwing = new ThrowingDeleteStorage(harness.Storage.Inner, new OperationCanceledException());
            var reclaimer = new FurionPluginReclaimer(throwing, harness.Environment, harness.Options, harness.Clock, NullLogger<FurionPluginReclaimer>.Instance);

            await Assert.That(() => reclaimer.ReclaimImmediatelyAsync(harness.PluginId, eraseData: true, cancellationToken)).Throws<OperationCanceledException>();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 验证轮询回收在令牌已取消时立即抛出取消异常
    /// </summary>
    [Test]
    public async Task Reclaim_CanceledBeforeStart_PropagatesOperationCanceled()
    {
        var harness = await Harness.CreateAsync(callDelete: false);
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.That(() => harness.Reclaimer.ReclaimAsync(harness.PluginId, null, eraseInstall: true, eraseData: true, cancellation.Token)).Throws<OperationCanceledException>();
        }
        finally
        {
            harness.Dispose();
        }
    }

    /// <summary>
    /// 回收器测试的整套夹具
    /// </summary>
    /// <remarks>
    /// 创建可写临时目录，组装文件存储、假时钟、大脑配置与回收确认器。
    /// <c>CreateAsync</c> 按需创建插件安装目录与数据目录，<c>Dispose</c> 删除整个临时目录。
    /// <c>PumpOnceAsync</c> 与 <c>PumpUntilCompletedAsync</c> 推进假时钟驱动轮询。
    /// </remarks>
    private sealed class Harness : IDisposable
    {
        /// <summary>
        /// 测试插件标识
        /// </summary>
        private const string PluginIdValue = "reclaim-demo";

        /// <summary>
        /// 临时内容根目录
        /// </summary>
        private readonly string _root;

        /// <summary>
        /// 初始化夹具
        /// </summary>
        /// <param name="root">临时内容根目录</param>
        /// <param name="environment">假宿主环境</param>
        /// <param name="options">大脑配置</param>
        /// <param name="storage">计数文件存储</param>
        /// <param name="clock">假时钟</param>
        /// <param name="reclaimer">回收确认器</param>
        private Harness(string root, TestHelpers.FakeEnvironment environment, FurionOptions options, CountingStorage storage, FakeTimeProvider clock, FurionPluginReclaimer reclaimer)
        {
            _root = root;
            Environment = environment;
            Options = options;
            Storage = storage;
            Clock = clock;
            Reclaimer = reclaimer;
        }

        /// <summary>
        /// 假宿主环境
        /// </summary>
        public TestHelpers.FakeEnvironment Environment { get; }

        /// <summary>
        /// 大脑配置
        /// </summary>
        public FurionOptions Options { get; }

        /// <summary>
        /// 计数文件存储
        /// </summary>
        public CountingStorage Storage { get; }

        /// <summary>
        /// 假时钟
        /// </summary>
        public FakeTimeProvider Clock { get; }

        /// <summary>
        /// 回收确认器
        /// </summary>
        public FurionPluginReclaimer Reclaimer { get; }

        /// <summary>
        /// 测试插件标识
        /// </summary>
        public string PluginId => PluginIdValue;

        /// <summary>
        /// 插件安装目录
        /// </summary>
        public string InstallPath => Storage.Inner.GetInstallPath(PluginId);

        /// <summary>
        /// 插件数据目录
        /// </summary>
        public string DataPath => Path.Combine(Environment.ContentRootPath, Options.PluginHost.DataDirectory, PluginId);

        /// <summary>
        /// 创建夹具并按需落地插件目录与数据目录
        /// </summary>
        /// <param name="callDelete">是否创建待删除目录</param>
        /// <returns>夹具实例</returns>
        public static async Task<Harness> CreateAsync(bool callDelete)
        {
            var root = TestHelpers.CreateTempDirectory();
            var environment = new TestHelpers.FakeEnvironment(root);
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    StartupTimeout = TimeSpan.FromSeconds(2),
                    ShutdownTimeout = TimeSpan.FromSeconds(2),
                    UnloadPollInterval = TimeSpan.FromMilliseconds(10),
                    UnloadTimeout = TimeSpan.FromMilliseconds(50)
                }
            };
            var inner = new FurionFileSystemPluginStorage(options, environment);
            var storage = new CountingStorage(inner);
            var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            var reclaimer = new FurionPluginReclaimer(storage, environment, options, clock, NullLogger<FurionPluginReclaimer>.Instance);

            var harness = new Harness(root, environment, options, storage, clock, reclaimer);
            if (callDelete)
            {
                Directory.CreateDirectory(inner.GetInstallPath(PluginIdValue));
                await File.WriteAllTextAsync(Path.Combine(inner.GetInstallPath(PluginIdValue), "furion-plugin.json"), "{}");
                Directory.CreateDirectory(Path.Combine(root, options.PluginHost.DataDirectory, PluginIdValue));
                await File.WriteAllTextAsync(Path.Combine(root, options.PluginHost.DataDirectory, PluginIdValue, "state.txt"), "x");
            }

            return harness;
        }

        /// <summary>
        /// 推进一个轮询间隔并让出线程
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task PumpOnceAsync(CancellationToken cancellationToken = default)
        {
            Clock.Advance(Options.PluginHost.UnloadPollInterval);
            await Task.Delay(20, cancellationToken);
        }

        /// <summary>
        /// 逐轮推进假时钟直到任务结束
        /// </summary>
        /// <param name="task">回收任务</param>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task PumpUntilCompletedAsync(Task task, CancellationToken cancellationToken = default)
        {
            for (var attempt = 0; attempt < 60 && !task.IsCompleted; attempt++)
            {
                await PumpOnceAsync();
            }

            await task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            TestHelpers.TryDeleteDirectory(_root);
        }
    }

    /// <summary>
    /// 测试用文件存储包装，统计删除调用次数
    /// </summary>
    /// <remarks>
    /// 包一层真实文件存储，<c>DeleteAsync</c> 先计数再按预设次数抛文件占用异常。
    /// 预设次数耗尽后走真实删除。
    /// </remarks>
    /// <param name="inner">被包装的真实文件存储</param>
    private sealed class CountingStorage(IFurionPluginStorage inner) : IFurionPluginStorage
    {
        /// <summary>
        /// 被包装的真实文件存储
        /// </summary>
        public IFurionPluginStorage Inner { get; } = inner;

        /// <summary>
        /// 删除调用次数
        /// </summary>
        public int DeleteCallCount { get; private set; }

        /// <summary>
        /// 剩余模拟删除失败的次数
        /// </summary>
        private int _deleteFailuresRemaining;

        /// <summary>
        /// 让接下来指定次数的删除抛出文件占用异常
        /// </summary>
        /// <param name="calls">连续失败的次数，传入 <see cref="int.MaxValue"/> 表示始终失败</param>
        public void FailDeletes(int calls) => _deleteFailuresRemaining = calls;

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => Inner.GetInstallPath(pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => Inner.GetPendingUpgradePath(pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => Inner.StageAsync(pluginId, package, cancellationToken);

        /// <inheritdoc />
        /// <exception cref="IOException">删除失败时抛出</exception>
        public async Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            DeleteCallCount++;
            if (_deleteFailuresRemaining > 0)
            {
                _deleteFailuresRemaining--;
                throw new IOException("Simulated delete failure: plugin files are locked by the running host.");
            }

            await Inner.DeleteAsync(pluginId, cancellationToken);
        }

        /// <inheritdoc />
        public string? Backup(string pluginId) => Inner.Backup(pluginId);

        /// <inheritdoc />
        public void RestoreBackup(string pluginId, string? backupId) => Inner.RestoreBackup(pluginId, backupId);

        /// <inheritdoc />
        public void DiscardBackup(string? backupId) => Inner.DiscardBackup(backupId);

        /// <inheritdoc />
        public void HoldInstalledForPendingUpgrade(string pluginId) => Inner.HoldInstalledForPendingUpgrade(pluginId);

        /// <inheritdoc />
        public string? ApplyPendingUpgrade(string pluginId) => Inner.ApplyPendingUpgrade(pluginId);

        /// <inheritdoc />
        public void DiscardPendingUpgrade(string pluginId) => Inner.DiscardPendingUpgrade(pluginId);

        /// <inheritdoc />
        public bool PendingUpgradeExists(string pluginId) => Inner.PendingUpgradeExists(pluginId);
    }

    /// <summary>
    /// 测试用文件存储包装，删除时固定抛异常
    /// </summary>
    /// <remarks>
    /// 包一层真实文件存储，删除时直接抛构造传入的异常。
    /// </remarks>
    /// <param name="inner">被包装的真实文件存储</param>
    /// <param name="error">删除时抛出的异常</param>
    private sealed class ThrowingDeleteStorage(IFurionPluginStorage inner, Exception error) : IFurionPluginStorage
    {
        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => inner.GetInstallPath(pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => inner.GetPendingUpgradePath(pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => inner.StageAsync(pluginId, package, cancellationToken);

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) => throw error;

        /// <inheritdoc />
        public string? Backup(string pluginId) => inner.Backup(pluginId);

        /// <inheritdoc />
        public void RestoreBackup(string pluginId, string? backupId) => inner.RestoreBackup(pluginId, backupId);

        /// <inheritdoc />
        public void DiscardBackup(string? backupId) => inner.DiscardBackup(backupId);

        /// <inheritdoc />
        public void HoldInstalledForPendingUpgrade(string pluginId) => inner.HoldInstalledForPendingUpgrade(pluginId);

        /// <inheritdoc />
        public string? ApplyPendingUpgrade(string pluginId) => inner.ApplyPendingUpgrade(pluginId);

        /// <inheritdoc />
        public void DiscardPendingUpgrade(string pluginId) => inner.DiscardPendingUpgrade(pluginId);

        /// <inheritdoc />
        public bool PendingUpgradeExists(string pluginId) => inner.PendingUpgradeExists(pluginId);
    }
}
