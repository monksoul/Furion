// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;
using Furion.Web.Pipeline;
using System.Collections;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 一万个插件批量安装、禁用、升级与卸载的规模测试
/// </summary>
/// <remarks>
/// 一万级指插件目录与注册中心的登记面。
/// 用仅清单的内存包且不激活，只验证记录、完整性文件、事件分桶、台账在一万条登记下的内存与归零。
/// 真实 .fpkg 装载与装载上下文回收见 FurionPluginRuntimeChainTests 与本类抽样回收用例。
/// FurionPluginRuntimeChainTests 默认 256 个真实激活插件，env FURION_RUNTIME_CHAIN_PLUGINS 可放大。
/// 规模与构建配置挂钩，Release 跑全量，Debug 跑缩小档，行为断言两种配置都执行。
/// 绝对耗时断言只在 Release 判定，Debug 只打印实际耗时。
/// </remarks>
[Category(FurionTestCategories.Scale)]
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionPluginScaleLifecycleTests
{
    /// <summary>
    /// 万级目录登记规模，簿记面，不激活、不建真实 ALC
    /// </summary>
    private static readonly int s_scale = TestHelpers.ScaleSize(10_000, 1_000);

    /// <summary>
    /// 三轮稳定性单轮规模
    /// </summary>
    private static readonly int s_roundScale = TestHelpers.ScaleSize(2_000, 512);

    /// <summary>
    /// 真实运行时宿主抽样规模
    /// </summary>
    private static readonly int s_runtimeScale = TestHelpers.ScaleSize(64, 16);

    /// <summary>
    /// 启用路径抽样数
    /// </summary>
    private static readonly int s_enableSample = TestHelpers.ScaleSize(64, 8);

    /// <summary>
    /// 每插件均摊成本对照的小规模
    /// </summary>
    private static readonly int s_amortizedScale = TestHelpers.ScaleSize(2_000, 500);

    /// <summary>
    /// 每插件均摊成本对照的放大规模
    /// </summary>
    private static readonly int s_extrapolatedScale = TestHelpers.ScaleSize(4_000, 1_000);

    /// <summary>
    /// 均摊成本对照的预热规模
    /// </summary>
    private static readonly int s_amortizedWarmupScale = TestHelpers.ScaleSize(500, 125);

    /// <summary>
    /// 每安装一个插件的平均耗时，规模翻倍后允许增长到原来的几倍
    /// </summary>
    private const double AmortizedGrowthCeiling = 2.5;

    /// <summary>
    /// 大规模安装的绝对耗时上限
    /// </summary>
    private static readonly TimeSpan s_amortizedLargeCeiling = TimeSpan.FromSeconds(120);

    /// <summary>
    /// 分组登记抽样步长
    /// </summary>
    private const int BucketStride = 10;

    /// <summary>
    /// 分组登记抽样数
    /// </summary>
    private static readonly int s_bucketSample = s_scale / BucketStride;

    /// <summary>
    /// 验证事件订阅清理用的测试事件
    /// </summary>
    /// <remarks>
    /// 插件订阅它验证订阅随卸载一起清掉。
    /// </remarks>
    /// <param name="Value">序号</param>
    private sealed record ScaleEvent(int Value);

    /// <summary>
    /// 不写真实磁盘的插件文件存储假实现
    /// </summary>
    /// <remarks>
    /// 只在内存字典里记录插件是否已落地，不复制完整包内容。
    /// 清单文件仍写入安装路径，供激活期的完整性校验读取。
    /// 安装路径按根目录拼出，供断言引用。
    /// 备份与残留清扫接口空转，恒返回成功。
    /// </remarks>
    private sealed class InMemoryPluginStorage : IFurionPluginStorage
    {
        /// <summary>
        /// 安装根目录
        /// </summary>
        private readonly string _root;

        /// <summary>
        /// 已落地插件标识
        /// </summary>
        private readonly ConcurrentDictionary<string, byte> _staged = new(StringComparer.Ordinal);

        /// <summary>
        /// 待重启升级插件标识
        /// </summary>
        private readonly ConcurrentDictionary<string, byte> _pendingUpgrades = new(StringComparer.Ordinal);

        /// <summary>
        /// 初始化进程内插件文件存储
        /// </summary>
        /// <param name="root">安装根目录</param>
        public InMemoryPluginStorage(string root) => _root = root;

        /// <summary>
        /// 已落地插件数
        /// </summary>
        public int Count => _staged.Count;

        /// <summary>
        /// 判断插件是否已落地
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <returns>是否已落地</returns>
        public bool Contains(string pluginId) => _staged.ContainsKey(pluginId);

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => Path.Combine(_root, pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => Path.Combine(_root, ".pending-upgrade", pluginId);

        /// <inheritdoc />
        public async Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken)
        {
            var installPath = GetInstallPath(pluginId);
            Directory.CreateDirectory(installPath);
            using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.GetEntry(FurionDefaults.ManifestFileName) is { } manifestEntry)
            {
                await using var source = manifestEntry.Open();
                await using var target = File.Create(Path.Combine(installPath, FurionDefaults.ManifestFileName));
                await source.CopyToAsync(target, cancellationToken);
            }

            _staged[pluginId] = 1;
        }

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            _staged.TryRemove(pluginId, out _);
            var installPath = GetInstallPath(pluginId);
            try
            {
                if (Directory.Exists(installPath))
                {
                    Directory.Delete(installPath, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public string? Backup(string pluginId) => null;

        /// <inheritdoc />
        public void RestoreBackup(string pluginId, string? backupId)
        {
        }

        /// <inheritdoc />
        public void DiscardBackup(string? backupId)
        {
        }

        /// <inheritdoc />
        public void HoldInstalledForPendingUpgrade(string pluginId)
        {
            _staged.TryRemove(pluginId, out _);
            _pendingUpgrades[pluginId] = 1;
        }

        /// <inheritdoc />
        public string? ApplyPendingUpgrade(string pluginId)
        {
            if (_pendingUpgrades.TryRemove(pluginId, out _))
            {
                _staged[pluginId] = 1;
            }

            return null;
        }

        /// <inheritdoc />
        public void DiscardPendingUpgrade(string pluginId)
        {
            _pendingUpgrades.TryRemove(pluginId, out _);
        }

        /// <inheritdoc />
        public bool PendingUpgradeExists(string pluginId) => _pendingUpgrades.ContainsKey(pluginId);

    }

    /// <summary>
    /// 规模测试自装配的上下文夹具
    /// </summary>
    /// <remarks>
    /// 装配大脑配置、宿主环境、事件总线、插件存储与注册中心。
    /// 存储与记录可用文件系统或进程内假实现。
    /// 释放时拆容器并删除自建临时目录。
    /// </remarks>
    private sealed class ScaleContext : IDisposable
    {
        /// <summary>
        /// 是否负责删除临时目录
        /// </summary>
        private readonly bool _ownsRoot;

        /// <summary>
        /// 初始化规模测试上下文
        /// </summary>
        /// <param name="fileSystemLedger">是否用文件系统存记录</param>
        /// <param name="fileSystemStorage">是否使用文件系统插件文件存储</param>
        /// <param name="root">共享临时目录，非空时不负责删除</param>
        public ScaleContext(bool fileSystemLedger, bool fileSystemStorage, string? root = null)
        {
            Root = root ?? TestHelpers.CreateTempDirectory();
            _ownsRoot = root is null;
            Options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    BundledDirectory = null,
                    PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
                    StartupTimeout = TimeSpan.FromSeconds(10),
                    ShutdownTimeout = TimeSpan.FromSeconds(10),
                },
            };
            HostEnvironment = new TestHelpers.FakeEnvironment(Root);
            Services = new ServiceCollection()
                .AddSingleton<IHostEnvironment>(HostEnvironment)
                .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
                .BuildServiceProvider();
            Bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
            MemoryStorage = fileSystemStorage ? null : new InMemoryPluginStorage(Path.Combine(Root, "memory-plugins"));
            Storage = MemoryStorage is null ? new FurionFileSystemPluginStorage(Options, HostEnvironment) : MemoryStorage;
            Store = fileSystemLedger
                ? new FurionFileSystemPluginStore(Options, HostEnvironment, NullLogger<FurionFileSystemPluginStore>.Instance)
                : new FurionInMemoryPluginStore();
            Ledger = new FurionPendingLedger(Options, HostEnvironment, NullLogger<FurionPendingLedger>.Instance);
            Host = new TestHelpers.FakePluginHost();
            Registry = new FurionPluginRegistry(
                new FurionPluginRegistryCore(
                    Store,
                    Storage,
                    Host,
                    Bus,
                    HostEnvironment,
                    Options,
                    Ledger,
                    NullLogger<FurionPluginRegistry>.Instance,
                    TimeProvider: null,
                    Reclaimer: null),
                new FurionPluginRegistryIntegrations(
                    new FurionPackageSignatureProtocol(),
                    ExternalProcessHost: null,
                    Catalog: null,
                    ResidueDiagnoser: null,
                    TrustStore: null,
                    Services: null));
        }

        /// <summary>
        /// 临时目录
        /// </summary>
        public string Root { get; }

        /// <summary>
        /// 大脑配置
        /// </summary>
        public FurionOptions Options { get; }

        /// <summary>
        /// 宿主环境
        /// </summary>
        public TestHelpers.FakeEnvironment HostEnvironment { get; }

        /// <summary>
        /// 服务提供器
        /// </summary>
        public ServiceProvider Services { get; }

        /// <summary>
        /// 事件总线
        /// </summary>
        public FurionEventBus Bus { get; }

        /// <summary>
        /// 进程内插件文件存储，使用文件系统存储时为空
        /// </summary>
        public InMemoryPluginStorage? MemoryStorage { get; }

        /// <summary>
        /// 插件文件存储
        /// </summary>
        public IFurionPluginStorage Storage { get; }

        /// <summary>
        /// 插件记录存储
        /// </summary>
        public IFurionPluginStore Store { get; }

        /// <summary>
        /// 待重启与待清理记录
        /// </summary>
        public FurionPendingLedger Ledger { get; }

        /// <summary>
        /// 记录型插件装载宿主
        /// </summary>
        public TestHelpers.FakePluginHost Host { get; }

        /// <summary>
        /// 插件注册中心
        /// </summary>
        public FurionPluginRegistry Registry { get; }

        /// <summary>
        /// 记录文件目录
        /// </summary>
        public string RecordDirectory => Path.Combine(Root, Options.PluginHost.DataDirectory, "records");

        /// <summary>
        /// 完整性哈希表目录
        /// </summary>
        public string IntegrityDirectory => Path.Combine(Root, Options.PluginHost.DataDirectory, "integrity");

        /// <summary>
        /// 记录文件数
        /// </summary>
        public int RecordFileCount => Directory.Exists(RecordDirectory) ? Directory.GetFiles(RecordDirectory, "*.json").Length : 0;

        /// <summary>
        /// 完整性哈希表文件数
        /// </summary>
        public int IntegrityFileCount => Directory.Exists(IntegrityDirectory) ? Directory.GetFiles(IntegrityDirectory, "*.json").Length : 0;

        /// <summary>
        /// 创建共享同一记录文件与目录的重放上下文
        /// </summary>
        /// <returns>重放上下文</returns>
        public ScaleContext CreateReplay() => new(fileSystemLedger: true, fileSystemStorage: false, Root);

        /// <inheritdoc />
        public void Dispose()
        {
            Services.Dispose();
            if (!_ownsRoot)
            {
                return;
            }

            TestHelpers.TryDeleteDirectory(Root);
        }
    }

    /// <summary>
    /// 一万个插件批量安装、禁用再卸载，记录要能落盘和重新读回，卸载后每一项都清干净
    /// </summary>
    /// <remarks>
    /// 耗时断言只在 Release 生效。
    /// 托管分配上限 4 GiB，第二代回收上限 200，均按本机测得量级留四倍以上余量。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandPlugins_InstallDisableUninstall_PersistsLedgerAndZeroesEveryBucket(CancellationToken cancellationToken)
        => await FurionScaleCoreRunner.RunOnceAsync("install-uninstall", Core_TenThousandPlugins_InstallDisableUninstall_PersistsLedgerAndZeroesEveryBucket, cancellationToken);

    /// <summary>
    /// 万级插件安装禁用卸载规模用例的共享执行主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    internal async Task Core_TenThousandPlugins_InstallDisableUninstall_PersistsLedgerAndZeroesEveryBucket(CancellationToken cancellationToken)
    {
        using var context = new ScaleContext(fileSystemLedger: true, fileSystemStorage: false);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var baseline = GC.GetTotalMemory(true);
        var allocationsBefore = GC.GetTotalAllocatedBytes(precise: true);
        var packageSize = 0L;
        var stopwatch = Stopwatch.StartNew();
        var process = Process.GetCurrentProcess();
        var cpuBefore = process.TotalProcessorTime;
        var gen2Before = GC.CollectionCount(2);
        for (var index = 0; index < s_scale; index++)
        {
            using var package = CreatePackage(PluginId(index));
            await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
            if (index == 0)
            {
                packageSize = package.Length;
            }
        }

        var installElapsed = stopwatch.Elapsed;
        var installed = context.Registry.Installed;
        await Assert.That(installed).Count().IsEqualTo(s_scale);
        await Assert.That(installed).All(record => record.State == FurionPluginState.Installed);
        await Assert.That(installed.Select(static record => record.PluginId).Distinct(StringComparer.Ordinal)).Count().IsEqualTo(s_scale);
        await Assert.That(installed[0].PluginId).IsEqualTo(PluginId(0));
        await Assert.That(installed[^1].PluginId).IsEqualTo(PluginId(s_scale - 1));
        await Assert.That(packageSize is > 0 and < 1024).IsTrue().Because($"package size was {packageSize} bytes");
        await Assert.That(context.RecordFileCount).IsEqualTo(s_scale);
        await Assert.That(context.IntegrityFileCount).IsEqualTo(s_scale);
        await Assert.That(installed[0].InstallPath).IsEqualTo(context.Storage.GetInstallPath(PluginId(0)));

        var ledger = await File.ReadAllTextAsync(Path.Combine(context.RecordDirectory, PluginId(s_scale - 1) + ".json"), cancellationToken);
        await Assert.That(ledger).Contains(PluginId(s_scale - 1));
        await Assert.That(ledger).Contains("installed");

        using (var replay = context.CreateReplay())
        {
            await replay.Registry.InitializeAsync(cancellationToken);
            var reloaded = replay.Registry.Installed;
            await Assert.That(reloaded).Count().IsEqualTo(s_scale);
            await Assert.That(reloaded[0].PluginId).IsEqualTo(PluginId(0));
            await Assert.That(reloaded[^1].PluginId).IsEqualTo(PluginId(s_scale - 1));
            await Assert.That(reloaded).All(record => record.State == FurionPluginState.Installed);
            await Assert.That(replay.Registry.Find(PluginId(17))!.InstallPath).IsEqualTo(context.Storage.GetInstallPath(PluginId(17)));
            await Assert.That(replay.Registry.IsInstalled(PluginId(s_scale - 1))).IsTrue();
        }

        var frameworkSubscriptions = context.Bus.SubscriptionCount();
        for (var index = 0; index < s_enableSample; index++)
        {
            var pluginId = PluginId(index * BucketStride);
            context.Bus.Subscribe<ScaleEvent>((_, _) => Task.CompletedTask, pluginId);
            var enabled = await context.Registry.EnableAsync(pluginId, cancellationToken);
            var enabledRecord = (await Assert.That(enabled).HasSingleItem())!;
            await Assert.That(enabledRecord.State).IsEqualTo(FurionPluginState.Enabled).Because($"plugin {enabledRecord.PluginId} state={enabledRecord.State} failure={enabledRecord.Failure}");
        }

        await Assert.That(context.Registry.Installed.Count(static record => record.State == FurionPluginState.Enabled)).IsEqualTo(s_enableSample);
        await Assert.That(context.Registry.IsActive(PluginId(0))).IsTrue();
        await Assert.That(context.Registry.IsActive(PluginId(s_scale - 1))).IsFalse();
        await Assert.That(context.Bus.SubscriptionCount()).IsEqualTo(s_enableSample + frameworkSubscriptions);

        var disableElapsed = TimeSpan.Zero;
        for (var index = 0; index < s_scale; index += BucketStride)
        {
            stopwatch.Restart();
            var disabledChain = await context.Registry.DisableAsync(PluginId(index), null, cancellationToken);
            disableElapsed += stopwatch.Elapsed;
            await Assert.That((await Assert.That(disabledChain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Disabled);
        }

        var afterDisable = context.Registry.Installed;
        await Assert.That(afterDisable).Count().IsEqualTo(s_scale);
        await Assert.That(afterDisable.Count(static record => record.State == FurionPluginState.Disabled)).IsEqualTo(s_bucketSample);
        await Assert.That(context.RecordFileCount).IsEqualTo(s_scale);
        await Assert.That(context.IntegrityFileCount).IsEqualTo(s_scale);
        await Assert.That(context.Bus.SubscriptionCount()).IsEqualTo(frameworkSubscriptions);
        if (context.MemoryStorage is { } memoryStorage)
        {
            await Assert.That(memoryStorage.Contains(PluginId(s_scale - 1))).IsTrue();
            await Assert.That(memoryStorage.Count).IsEqualTo(s_scale);
        }

        await Assert.That(context.Registry.FindDependents(PluginId(0))).IsEmpty();
        await Assert.That(FurionPluginDependencyResolver.SortByDependencies(context.Registry.Installed)).Count().IsEqualTo(s_scale);

        for (var index = 0; index < s_scale; index += BucketStride)
        {
            context.Bus.Subscribe<ScaleEvent>((_, _) => Task.CompletedTask, PluginId(index));
        }

        await Assert.That(context.Bus.SubscriptionCount()).IsEqualTo(s_bucketSample + frameworkSubscriptions);

        stopwatch.Restart();
        for (var index = 0; index < s_scale; index++)
        {
            await context.Registry.UninstallAsync(PluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        var uninstallElapsed = stopwatch.Elapsed;
        await context.Registry.DrainReclamationsAsync(null, cancellationToken);
        await Assert.That(context.Registry.Installed).IsEmpty();
        await Assert.That(context.Registry.IsInstalled(PluginId(0))).IsFalse();
        await Assert.That(context.Registry.IsInstalled(PluginId(s_scale - 1))).IsFalse();
        await Assert.That(context.RecordFileCount).IsEqualTo(0);
        await Assert.That(context.IntegrityFileCount).IsEqualTo(0);
        await Assert.That(context.Bus.SubscriptionCount()).IsEqualTo(frameworkSubscriptions);
        await Assert.That(context.Registry.FindDependents(PluginId(0))).IsEmpty();
        await Assert.That(FurionPluginDependencyResolver.SortByDependencies(context.Registry.Installed)).IsEmpty();
        await Assert.That(context.Registry.PendingCleanup).IsEmpty();
        await Assert.That(context.Registry.PendingRestarts).IsEmpty();
        await Assert.That(context.Ledger.GetCleanups()).IsEmpty();
        await Assert.That(context.Ledger.GetRestarts()).IsEmpty();
        if (context.MemoryStorage is { } clearedStorage)
        {
            await Assert.That(clearedStorage.Count).IsEqualTo(0);
            await Assert.That(clearedStorage.Contains(PluginId(0))).IsFalse();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var residentAfter = GC.GetTotalMemory(true);
        var cpu = process.TotalProcessorTime - cpuBefore;
        var gen2 = GC.CollectionCount(2) - gen2Before;
        TestContext.Current!.Output.WriteLine($"DIAG plugin-scale items={s_scale} install={installElapsed.TotalSeconds:n1}s uninstall={uninstallElapsed.TotalSeconds:n1}s cpu={cpu.TotalSeconds:n1}s gen2={gen2} resident+={(residentAfter - baseline) / 1024.0 / 1024.0:n1}MB");
        TestHelpers.AssertWithinTimingBudget(installElapsed, TimeSpan.FromSeconds(180), $"installs at {s_scale} plugins");
        TestHelpers.AssertWithinTimingBudget(disableElapsed, TimeSpan.FromSeconds(60), $"sampled disables under {s_scale} records");
        TestHelpers.AssertWithinTimingBudget(uninstallElapsed, TimeSpan.FromSeconds(180), $"uninstalls at {s_scale} plugins");
        await Assert.That(GC.GetTotalMemory(true) - baseline < 256L * 1024 * 1024).IsTrue().Because($"scale run held {(GC.GetTotalMemory(true) - baseline) / 1024 / 1024}MB");

        var allocated = GC.GetTotalAllocatedBytes(precise: true) - allocationsBefore;
        await Assert.That(allocated < 4L * 1024 * 1024 * 1024).IsTrue().Because($"managed allocation exceeded the 4 GiB ceiling with 4x headroom over the measured magnitude; actual {allocated / 1024 / 1024}MB");
        await Assert.That(gen2 < 200).IsTrue().Because($"generation-2 collections exceeded the 200 ceiling with 6x headroom over the measured magnitude; actual {gen2}");
    }

    /// <summary>
    /// 一万个插件串成长链和一个插件被一万个依赖两种极端形状，排序、找依赖和卸载计划都要正确
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task DependencyTopology_TenThousandChainAndFanOut_ResolveAndDeleteStayBounded(CancellationToken cancellationToken)
    {
        var chain = CreateChain(s_scale);
        var byId = chain.ToDictionary(static record => record.PluginId, StringComparer.Ordinal);
        var stopwatch = Stopwatch.StartNew();
        var sorted = FurionPluginDependencyResolver.SortByDependencies(chain);
        var sortElapsed = stopwatch.Elapsed;
        await Assert.That(sorted).Count().IsEqualTo(s_scale);
        await Assert.That(sorted[0].PluginId).IsEqualTo("chain-000000");
        await Assert.That(sorted[^1].PluginId).IsEqualTo(ChainPluginId(s_scale - 1));
        TestHelpers.AssertWithinTimingBudget(sortElapsed, TimeSpan.FromSeconds(20), $"deep chain sort at {s_scale} plugins");

        var cyclic = CreateChain(s_scale);
        cyclic[0] = CloseChainIntoCycle(cyclic[0]);
        stopwatch.Restart();
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.SortByDependencies(cyclic)).ThrowsExactly<FurionPluginDependencyException>())!;
        var cycleElapsed = stopwatch.Elapsed;
        await Assert.That(exception.Message).StartsWith("Dependency cycle detected: chain-000000");
        await Assert.That(exception.Message).EndsWith("chain-000000.");
        TestHelpers.AssertWithinTimingBudget(cycleElapsed, TimeSpan.FromSeconds(20), $"deep chain cycle detection at {s_scale} plugins");

        var wide = CreateFanOut(s_scale);
        stopwatch.Restart();
        var dependents = FurionPluginDependencyResolver.FindDependents("wide-000000", wide);
        var dependentsElapsed = stopwatch.Elapsed;
        await Assert.That(dependents).Count().IsEqualTo(s_scale - 1);
        await Assert.That(dependents[0]).IsEqualTo("wide-000001");
        TestHelpers.AssertWithinTimingBudget(dependentsElapsed, TimeSpan.FromSeconds(20), $"fan-out dependents at {s_scale} plugins");

        stopwatch.Restart();
        var plan = FurionPluginDependencyResolver.PlanUninstall("wide-000000", wide, cascade: true);
        var planElapsed = stopwatch.Elapsed;
        await Assert.That(plan.Order).Count().IsEqualTo(s_scale);
        await Assert.That(plan.Order[^1]).IsEqualTo("wide-000000");
        TestHelpers.AssertWithinTimingBudget(planElapsed, TimeSpan.FromSeconds(60), $"fan-out cascade plan at {s_scale} plugins");

        stopwatch.Restart();
        var installPlan = FurionPluginDependencyResolver.PlanInstall(chain[511].Manifest, id => byId.GetValueOrDefault(id));
        var installPlanElapsed = stopwatch.Elapsed;
        await Assert.That(installPlan.Missing).IsEmpty();
        await Assert.That(installPlan.Order).Count().IsEqualTo(512);
        await Assert.That(installPlan.Order[0]).IsEqualTo("chain-000000");
        await Assert.That(installPlan.Order[^2]).IsEqualTo("chain-000510");
        await Assert.That(installPlan.Order[^1]).IsEqualTo("chain-000511");
        TestHelpers.AssertWithinTimingBudget(installPlanElapsed, TimeSpan.FromSeconds(10), $"deep chain install plan at {s_scale} plugins");
        await Task.CompletedTask;
    }

    /// <summary>
    /// 连续三轮安装启用禁用卸载，程序不崩、每轮结束都清干净、内存不一轮比一轮高
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    public async Task Lifecycle_ThreeRounds_NoCrashNoLeakAndBoundedRoundGrowth(CancellationToken cancellationToken)
    {
        using var context = new ScaleContext(fileSystemLedger: false, fileSystemStorage: false);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var baseline = GC.GetTotalMemory(true);
        var frameworkSubscriptions = context.Bus.SubscriptionCount();
        var rounds = new long[4];
        var stopwatch = Stopwatch.StartNew();
        for (var round = 1; round <= 3; round++)
        {
            for (var index = 0; index < s_roundScale; index++)
            {
                using var package = CreatePackage(RoundPluginId(round, index));
                var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
                await Assert.That(chain).HasSingleItem();
            }

            await Assert.That(context.Registry.Installed).Count().IsEqualTo(s_roundScale);

            for (var index = 0; index < s_enableSample; index++)
            {
                var enabled = await context.Registry.EnableAsync(RoundPluginId(round, index * (s_roundScale / s_enableSample)), cancellationToken);
                var enabledRecord = (await Assert.That(enabled).HasSingleItem())!;
                await Assert.That(enabledRecord.State).IsEqualTo(FurionPluginState.Enabled).Because($"round {round} plugin {enabledRecord.PluginId} state={enabledRecord.State} failure={enabledRecord.Failure}");
            }

            await Assert.That(context.Registry.Installed.Count(static record => record.State == FurionPluginState.Enabled)).IsEqualTo(s_enableSample);

            for (var index = 0; index < s_roundScale; index++)
            {
                await context.Registry.DisableAsync(RoundPluginId(round, index), null, cancellationToken);
            }

            var disabledRecords = context.Registry.Installed;
            await Assert.That(disabledRecords).Count().IsEqualTo(s_roundScale);
            await Assert.That(disabledRecords).All(record => record.State == FurionPluginState.Disabled);
            await Assert.That(context.IntegrityFileCount).IsEqualTo(s_roundScale);
            await Assert.That(context.MemoryStorage).IsNotNull();
            await Assert.That(context.MemoryStorage!.Count).IsEqualTo(s_roundScale);

            for (var index = 0; index < s_roundScale; index++)
            {
                await context.Registry.UninstallAsync(RoundPluginId(round, index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
            }

            await context.Registry.DrainReclamationsAsync(null, cancellationToken);
            await Assert.That(context.Registry.Installed).IsEmpty();
            await Assert.That(context.RecordFileCount).IsEqualTo(0);
            await Assert.That(context.IntegrityFileCount).IsEqualTo(0);
            await Assert.That(context.Bus.SubscriptionCount()).IsEqualTo(frameworkSubscriptions);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            rounds[round] = GC.GetTotalMemory(true);
        }

        await Assert.That(rounds[2] - rounds[1] < 48L * 1024 * 1024).IsTrue().Because($"round two grew {rounds[2] - rounds[1]} bytes");
        await Assert.That(rounds[3] - rounds[2] < 48L * 1024 * 1024).IsTrue().Because($"round three grew {rounds[3] - rounds[2]} bytes");
        await Assert.That(rounds[3] - baseline < 96L * 1024 * 1024).IsTrue().Because($"three rounds held {rounds[3] - baseline} bytes");
        TestHelpers.AssertWithinTimingBudget(stopwatch.Elapsed, TimeSpan.FromSeconds(240), $"three scale rounds at {s_roundScale} plugins per round");
    }

    /// <summary>
    /// 安装插件的平均耗时不随插件数量翻倍而明显变长
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    public async Task InstallScaling_AmortizedCostPerPlugin_StaysLinearAcrossScales(CancellationToken cancellationToken)
    {
        await MeasureInstallAsync(s_amortizedWarmupScale);

        var smallFirst = await MeasureInstallAsync(s_amortizedScale);
        var large = await MeasureInstallAsync(s_extrapolatedScale);
        var smallSecond = await MeasureInstallAsync(s_amortizedScale);

        var smallAmortized = (smallFirst.Elapsed + smallSecond.Elapsed).TotalMilliseconds / 2 / s_amortizedScale;
        var largeAmortized = large.Elapsed.TotalMilliseconds / s_extrapolatedScale;
        var ratio = largeAmortized / smallAmortized;

        await Assert.That(smallFirst.Installed).IsEqualTo(s_amortizedScale);
        await Assert.That(smallSecond.Installed).IsEqualTo(s_amortizedScale);
        await Assert.That(large.Installed).IsEqualTo(s_extrapolatedScale);
        TestHelpers.AssertWithinTimingBudget(large.Elapsed, s_amortizedLargeCeiling, $"installs at {s_extrapolatedScale} plugins");
        await Assert.That(ratio <= AmortizedGrowthCeiling).IsTrue().Because($"amortized install cost per plugin grew from {smallAmortized:n3}ms at {s_amortizedScale} plugins to {largeAmortized:n3}ms at {s_extrapolatedScale} plugins (ratio {ratio:n2}, ceiling {AmortizedGrowthCeiling:n2})");
    }

    /// <summary>
    /// 一万个插件批量升到新版本，版本号都推进，升级后再卸载不留下残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandPlugins_UpgradeAllVersions_BumpAndUninstallZeroResidue(CancellationToken cancellationToken)
        => await FurionScaleCoreRunner.RunOnceAsync("upgrade", Core_TenThousandPlugins_UpgradeAllVersions_BumpAndUninstallZeroResidue, cancellationToken);

    /// <summary>
    /// 万级插件升级规模用例的共享执行主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    internal async Task Core_TenThousandPlugins_UpgradeAllVersions_BumpAndUninstallZeroResidue(CancellationToken cancellationToken)
    {
        using var context = new ScaleContext(fileSystemLedger: true, fileSystemStorage: false);
        for (var index = 0; index < s_scale; index++)
        {
            using var package = CreateVersionedPackage(PluginId(index), "1.0.0");
            await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        }

        await Assert.That(context.Registry.Installed).Count().IsEqualTo(s_scale);
        await Assert.That(context.Registry.Installed).All(record => record.Manifest.Version.ToString() == "1.0.0");

        var upgradedEvents = new ConcurrentBag<FurionPluginUpgradedEvent>();
        using var upgradeSubscription = context.Bus.Subscribe<FurionPluginUpgradedEvent>((payload, _) =>
        {
            upgradedEvents.Add(payload);
            return Task.CompletedTask;
        });

        var stopwatch = Stopwatch.StartNew();
        for (var index = 0; index < s_scale; index++)
        {
            using var package = CreateVersionedPackage(PluginId(index), "2.0.0");
            var chain = await context.Registry.UpgradeAsync(package, null, cancellationToken);
            await Assert.That(chain).HasSingleItem();
            await Assert.That((await Assert.That(chain).HasSingleItem())!.Manifest.Version.ToString()).IsEqualTo("2.0.0");
        }

        var upgradeElapsed = stopwatch.Elapsed;
        await Assert.That(context.Registry.Installed).Count().IsEqualTo(s_scale);
        await Assert.That(context.Registry.Installed).All(record => record.Manifest.Version.ToString() == "2.0.0");
        await Assert.That(upgradedEvents).Count().IsEqualTo(s_scale);
        foreach (var evt in upgradedEvents)
        {
            await Assert.That(evt.FromVersion.ToString()).IsEqualTo("1.0.0");
            await Assert.That(evt.ToVersion.ToString()).IsEqualTo("2.0.0");
        }

        for (var index = 0; index < s_scale; index++)
        {
            await context.Registry.UninstallAsync(PluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        await context.Registry.DrainReclamationsAsync(null, cancellationToken);
        await Assert.That(context.Registry.Installed).IsEmpty();
        await Assert.That(context.RecordFileCount).IsEqualTo(0);
        await Assert.That(context.IntegrityFileCount).IsEqualTo(0);
        TestHelpers.AssertWithinTimingBudget(upgradeElapsed, TimeSpan.FromSeconds(360), $"upgrades at {s_scale} plugins");
    }

    /// <summary>
    /// 一万个仅清单前端包走真实文件系统存储安装再卸载，磁盘与账本都归零
    /// </summary>
    /// <remarks>
    /// 使用真实文件系统存储，覆盖 zip 解析、目录写入、完整性哈希与目录删除。
    /// 包内不含入口程序集且安装后不激活，只验证存储与账本规模，不覆盖运行时装载。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task TenThousandPlugins_RealFileSystemStorage_InstallUninstallLeaveNoResidue(CancellationToken cancellationToken)
    {
        using var context = new ScaleContext(fileSystemLedger: true, fileSystemStorage: true);
        var installRoot = Path.Combine(context.Root, context.Options.PluginHost.InstallDirectory);
        var stopwatch = Stopwatch.StartNew();
        for (var index = 0; index < s_scale; index++)
        {
            using var package = CreatePackage(PluginId(index));
            await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        }

        var installElapsed = stopwatch.Elapsed;
        await Assert.That(context.Registry.Installed).Count().IsEqualTo(s_scale);
        await Assert.That(Directory.GetDirectories(installRoot)).Count().IsEqualTo(s_scale);
        await Assert.That(context.RecordFileCount).IsEqualTo(s_scale);
        await Assert.That(context.IntegrityFileCount).IsEqualTo(s_scale);

        stopwatch.Restart();
        for (var index = 0; index < s_scale; index++)
        {
            await context.Registry.UninstallAsync(PluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        var uninstallElapsed = stopwatch.Elapsed;
        await context.Registry.DrainReclamationsAsync(null, cancellationToken);
        await Assert.That(context.Registry.Installed).IsEmpty();
        await Assert.That(Directory.Exists(installRoot) ? Directory.GetDirectories(installRoot).Length : 0).IsEqualTo(0);
        await Assert.That(context.RecordFileCount).IsEqualTo(0);
        await Assert.That(context.IntegrityFileCount).IsEqualTo(0);
        await Assert.That(context.Registry.PendingCleanup).IsEmpty();
        await Assert.That(context.Registry.PendingRestarts).IsEmpty();
        TestContext.Current!.Output.WriteLine($"DIAG real-fs-plugin-scale items={s_scale} install={installElapsed.TotalSeconds:n1}s uninstall={uninstallElapsed.TotalSeconds:n1}s");
    }

    /// <summary>
    /// 用全新上下文安装指定数量的插件并记下耗时
    /// </summary>
    /// <param name="count">插件数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>安装耗时与安装数</returns>
    private static async Task<(TimeSpan Elapsed, int Installed)> MeasureInstallAsync(int count, CancellationToken cancellationToken = default)
    {
        using var context = new ScaleContext(fileSystemLedger: true, fileSystemStorage: false);
        var stopwatch = Stopwatch.StartNew();
        for (var index = 0; index < count; index++)
        {
            using var package = CreatePackage(PluginId(index));
            await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        }

        stopwatch.Stop();
        return (stopwatch.Elapsed, context.Registry.Installed.Count);
    }

    /// <summary>
    /// 抽样几十个真实插件，卸载后在途请求、接口和装载上下文都跟着清掉
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    public async Task RuntimeHost_SampledPlugins_UninstallClearsRequestsEndpointsAndLoadContexts(CancellationToken cancellationToken)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null,
                StartupTimeout = TimeSpan.FromSeconds(10),
                ShutdownTimeout = TimeSpan.FromSeconds(10),
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        };
        using var graph = await HostGraph.Build(options);
        var registry = graph.Registry;
        var host = graph.Host;
        var requests = graph.Tracker;
        var endpoints = graph.EndpointSource;

        for (var index = 0; index < s_runtimeScale; index++)
        {
            using var package = CreateRuntimePackage(RuntimePluginId(index));
            var chain = await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            var activated = (await Assert.That(chain).HasSingleItem())!;
            await Assert.That(activated.State).IsEqualTo(FurionPluginState.Enabled).Because($"plugin {activated.PluginId} state={activated.State} failure={activated.Failure}");
        }

        await Assert.That(registry.Installed).Count().IsEqualTo(s_runtimeScale);
        await Assert.That(host.GetAssemblies()).Count().IsEqualTo(s_runtimeScale);
        await Assert.That(endpoints.Endpoints).Count().IsEqualTo(s_runtimeScale);
        var handles = new FurionPluginRequestIdentity[s_runtimeScale];
        var httpContext = new DefaultHttpContext();
        for (var index = 0; index < s_runtimeScale; index++)
        {
            handles[index] = requests.Register(RuntimePluginId(index), httpContext);
        }

        await Assert.That(CountBucket(requests, "_requests")).IsEqualTo(s_runtimeScale);
        var contexts = await CaptureLoadContexts(host, [RuntimePluginId(0), RuntimePluginId(1), RuntimePluginId(s_runtimeScale / 2), RuntimePluginId(s_runtimeScale - 1)]);
        await Assert.That(contexts).Count().IsEqualTo(4);

        for (var index = 0; index < s_runtimeScale; index++)
        {
            await registry.UninstallAsync(RuntimePluginId(index), new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        await registry.DrainReclamationsAsync(null, cancellationToken);
        await Assert.That(registry.Installed).IsEmpty();
        await Assert.That(host.GetAssemblies()).IsEmpty();
        await Assert.That(endpoints.Endpoints).IsEmpty();
        await Assert.That(CountBucket(requests, "_requests")).IsEqualTo(0);
        await Assert.That(handles).All(handle => handle.Cancellation.IsCancellationRequested);
        await Assert.That(Enumerable.Range(0, s_runtimeScale)).All(index => requests.Count(RuntimePluginId(index)) == 0);

        for (var attempt = 0; attempt < 60 && contexts.Any(static reference => reference.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            if (contexts.Any(static reference => reference.IsAlive))
            {
                await Task.Delay(250, cancellationToken);
            }
        }

        await Assert.That(contexts).All(reference => !(reference.IsAlive));
    }

    /// <summary>
    /// 构建仅含清单的精简插件包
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
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        return TestHelpers.PackageWithManifest(manifest);
    }

    /// <summary>
    /// 构建指定版本的精简插件包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">语义版本</param>
    /// <returns>包流</returns>
    private static MemoryStream CreateVersionedPackage(string pluginId, string version)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = version,
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        return TestHelpers.PackageWithManifest(manifest);
    }

    /// <summary>
    /// 打一个带测试插件程序集的插件包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>包流</returns>
    private static MemoryStream CreateRuntimePackage(string pluginId)
    {
        var manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = "1.0.0", Entry = "Furion.TestPlugin.dll" };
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

    /// <summary>
    /// 捕获抽样插件装载上下文弱引用
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <param name="pluginIds">抽样插件标识</param>
    /// <returns>装载上下文弱引用清单</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference>> CaptureLoadContexts(FurionPluginRuntimeHost host, string[] pluginIds)
    {
        var references = new List<WeakReference>(pluginIds.Length);
        foreach (var pluginId in pluginIds)
        {
            var assembly = host.GetAssembly(pluginId);
            await Assert.That(assembly).IsNotNull();
            await Assert.That(host.GetPlugin(pluginId)).IsNotNull();
            references.Add(new WeakReference(AssemblyLoadContext.GetLoadContext(assembly!)!));
        }

        return references;
    }

    /// <summary>
    /// 依赖链节点标识
    /// </summary>
    /// <param name="index">节点序号</param>
    /// <returns>插件标识</returns>
    private static string ChainPluginId(int index) => "chain-" + index.ToString("D6");

    /// <summary>
    /// 扇出形状里的节点标识
    /// </summary>
    /// <param name="index">节点序号</param>
    /// <returns>插件标识</returns>
    private static string WidePluginId(int index) => "wide-" + index.ToString("D6");

    /// <summary>
    /// 构建万级深度依赖链
    /// </summary>
    /// <param name="count">节点数</param>
    /// <returns>节点清单，索引即拓扑序</returns>
    private static List<FurionPluginRecord> CreateChain(int count)
    {
        var records = new List<FurionPluginRecord>(count);
        for (var index = 0; index < count; index++)
        {
            var id = ChainPluginId(index);
            var dependencies = index == 0
                ? Array.Empty<FurionPluginDependency>()
                : [FurionPluginDependency.Parse(ChainPluginId(index - 1) + ">=1.0.0")];
            records.Add(new FurionPluginRecord
            {
                PluginId = id,
                Manifest = new FurionPluginManifest { Id = id, Name = id, Version = "1.0.0", Dependencies = dependencies },
                State = FurionPluginState.Enabled,
                InstalledAt = DateTimeOffset.UtcNow,
                InstallPath = "/scale/" + id
            });
        }

        return records;
    }

    /// <summary>
    /// 构建一万个插件都依赖同一个根的形状
    /// </summary>
    /// <param name="count">节点数</param>
    /// <returns>节点清单，首节点为被依赖根</returns>
    private static List<FurionPluginRecord> CreateFanOut(int count)
    {
        var root = FurionPluginDependency.Parse("wide-000000>=1.0.0");
        var records = new List<FurionPluginRecord>(count);
        for (var index = 0; index < count; index++)
        {
            var id = WidePluginId(index);
            records.Add(new FurionPluginRecord
            {
                PluginId = id,
                Manifest = new FurionPluginManifest { Id = id, Name = id, Version = "1.0.0", Dependencies = index == 0 ? [] : [root] },
                State = FurionPluginState.Enabled,
                InstalledAt = DateTimeOffset.UtcNow,
                InstallPath = "/scale/" + id
            });
        }

        return records;
    }

    /// <summary>
    /// 把链首节点的依赖指向链尾，闭环成环
    /// </summary>
    /// <param name="record">链首节点</param>
    /// <returns>闭环后的链首节点</returns>
    private static FurionPluginRecord CloseChainIntoCycle(FurionPluginRecord record) => new()
    {
        PluginId = record.PluginId,
        Manifest = new FurionPluginManifest { Id = record.PluginId, Name = record.Manifest.Name, Version = record.Manifest.Version, Dependencies = [FurionPluginDependency.Parse("chain-" + (s_scale - 1).ToString("D6") + ">=1.0.0")] },
        State = record.State,
        InstalledAt = record.InstalledAt,
        InstallPath = record.InstallPath
    };

    /// <summary>
    /// 读取私有分组字典条目数
    /// </summary>
    /// <param name="owner">持有者</param>
    /// <param name="fieldName">字段名</param>
    /// <returns>条目数</returns>
    private static async Task<int> CountBucket(object owner, string fieldName)
    {
        var field = owner.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        await Assert.That(field).IsNotNull();
        var value = field!.GetValue(owner);
        await Assert.That(value).IsNotNull();
        return ((ICollection)value!).Count;
    }

    /// <summary>
    /// 构建万级插件标识
    /// </summary>
    /// <param name="index">序号</param>
    /// <returns>插件标识</returns>
    private static string PluginId(int index) => "scale-" + index.ToString("D6");

    /// <summary>
    /// 构建单轮插件标识
    /// </summary>
    /// <param name="round">轮次</param>
    /// <param name="index">序号</param>
    /// <returns>插件标识</returns>
    private static string RoundPluginId(int round, int index) => "round-" + round + "-" + index.ToString("D6");

    /// <summary>
    /// 构建真实运行时宿主插件标识
    /// </summary>
    /// <param name="index">序号</param>
    /// <returns>插件标识</returns>
    private static string RuntimePluginId(int index) => "runtime-" + index.ToString("D6");
}
