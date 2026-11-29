// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Health;
using Furion.Hosting;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;

namespace Furion.Benchmarks.Diagnostics;

/// <summary>
/// 插件健康检查基准，测全量评估一批运行中插件要多久、分配多少内存
/// </summary>
/// <remarks>
/// 健康检查指按固定规则问一遍插件是否正常，再汇总成报告。
/// 检查包含并行锁、看门狗限时与内核信号检查。
/// 并发上限指同时最多放行多少个检查，看门狗限时指单个检查最多跑多久。
/// 看门狗指给插件调用加上最长等待时间的守卫，跑太久就判失败。
/// 插件数量由基准参数 PluginCount 决定，取值 8、16 或 64。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class HealthCheckBenchmarks
{
    /// <summary>
    /// 参与评估的插件数量，取值 8、16 或 64
    /// </summary>
    [Params(8, 16, 64)]
    public int PluginCount { get; set; }

    /// <summary>
    /// 健康检查执行器，负责跑完所有插件的检查项
    /// </summary>
    private FurionPluginHealthCheckExecutor _executor = default!;

    /// <summary>
    /// 服务提供器，供健康检查项构造
    /// </summary>
    private ServiceProvider _services = default!;

    /// <summary>
    /// 健康检查注册表，保存每个插件登记了哪些检查
    /// </summary>
    private FurionPluginHealthCheckRegistry _checks = default!;

    /// <summary>
    /// 基准开始前准备好注册表、插件记录与执行器
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _services = new ServiceCollection().BuildServiceProvider();
        _checks = new FurionPluginHealthCheckRegistry(NullLogger<FurionPluginHealthCheckRegistry>.Instance, new FurionOptions(), TimeProvider.System);
        var registry = new BenchmarkPluginRegistry();
        for (var index = 0; index < PluginCount; index++)
        {
            var pluginId = "bench.plugin." + index.ToString("D2", CultureInfo.InvariantCulture);
            _checks.RegisterPlugin(pluginId, typeof(HealthCheckBenchmarks).Assembly, _services, resources: null);
            registry.Running.Add(new FurionPluginRecord
            {
                PluginId = pluginId,
                Manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = "1.0.0" },
                State = FurionPluginState.Enabled,
                InstallPath = pluginId,
                InstalledAt = DateTimeOffset.UnixEpoch
            });
        }

        _executor = new FurionPluginHealthCheckExecutor(registry, _checks, new FurionOptions(), TimeProvider.System, NullLogger<FurionPluginHealthCheckExecutor>.Instance);
    }

    /// <summary>
    /// 基准结束后释放服务提供器
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _services.Dispose();

    /// <summary>
    /// 全量评估全部运行中插件
    /// </summary>
    /// <returns>健康报告清单</returns>
    [Benchmark(Baseline = true)]
    public Task<IReadOnlyList<FurionPluginHealthReport>> EvaluateAllAsync() => _executor.EvaluateAllAsync(CancellationToken.None);

    /// <summary>
    /// 基准用的健康检查项，不查外部资源且立即返回健康
    /// </summary>
    /// <remarks>
    /// 检查项指一段判断插件是否正常的逻辑。
    /// 本项不等待也不抛异常，固定返回健康。
    /// </remarks>
    public sealed class BenchmarkHealthCheck : IHealthCheck
    {
        /// <inheritdoc />
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(HealthCheckResult.Healthy("ok"));
    }

    /// <summary>
    /// 健康检查基准用的假插件注册中心
    /// </summary>
    /// <remarks>
    /// 替掉真实注册中心，只提供读取运行中插件清单这一面。
    /// 准备好的插件全部记为已启用，数量由基准参数 PluginCount 决定。
    /// 安装、卸载、启用、停用等写方法一律不实现，被调到就抛 NotSupportedException。
    /// </remarks>
    private sealed class BenchmarkPluginRegistry : IFurionPluginRegistry
    {
        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <summary>
        /// 运行中的插件记录清单
        /// </summary>
        public List<FurionPluginRecord> Running { get; } = [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => Running;

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => true;

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => Running.Find(record => string.Equals(record.PluginId, pluginId, StringComparison.Ordinal));

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public bool IsActive(string pluginId) => true;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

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
