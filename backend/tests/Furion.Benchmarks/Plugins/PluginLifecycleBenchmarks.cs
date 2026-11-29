// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Discovery;
using Furion.Events;
using Furion.Hosting;
using Furion.Plugins.Manifest;
using Furion.Plugins.Packaging;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Furion.Benchmarks.Plugins;

/// <summary>
/// 插件生命周期基准，测安装与卸载一个精简插件要多久、分配多少内存
/// </summary>
/// <remarks>
/// 生命周期指插件从安装到卸载的各个阶段。
/// 注册中心用内存存储，只测安装与卸载。
/// 不含把插件程序集装进装载上下文这一步，程序集装载另有基准。
/// 临时目录在收尾时整个删除，跑完不残留文件。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginLifecycleBenchmarks
{
    /// <summary>
    /// 打好的插件包字节
    /// </summary>
    private byte[] _package = [];

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private FurionPluginRegistry _registry = default!;

    /// <summary>
    /// 存放安装路径的临时目录
    /// </summary>
    private string _root = string.Empty;

    /// <summary>
    /// 插件标识
    /// </summary>
    private string _pluginId = string.Empty;

    /// <summary>
    /// 基准开始前建立注册中心并打好插件包
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "furion-bench-lifecycle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _pluginId = "acme-bench-plugin";
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null,
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        };
        var environment = new BenchEnvironment(_root);
        _registry = new FurionPluginRegistry(
            new FurionPluginRegistryCore(
                new MemoryPluginStore(),
                new MemoryPluginStorage(_root),
                new BenchPluginHost(),
                new FurionEventBus(NullLogger<FurionEventBus>.Instance),
                environment,
                options,
                new FurionPendingLedger(options, environment, NullLogger<FurionPendingLedger>.Instance),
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
        _registry.InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
        _package = BuildPackage(_pluginId);
    }

    /// <summary>
    /// 基准结束后删除临时目录
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        TryDelete(_root);
    }

    /// <summary>
    /// 尽力删除目录，删除本身失败不影响基准结论
    /// </summary>
    /// <remarks>
    /// 删除时忽略文件占用与权限异常。
    /// </remarks>
    /// <param name="directory">待删除目录</param>
    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 安装一个精简插件
    /// </summary>
    /// <returns>完成安装的任务</returns>
    [Benchmark(Baseline = true)]
    public async Task InstallAsync()
    {
        using var package = new MemoryStream(_package, writable: false);
        await _registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false, ReplaceExisting = true }, CancellationToken.None);
    }

    /// <summary>
    /// 安装后立即卸载一个精简插件
    /// </summary>
    /// <returns>完成卸载的任务</returns>
    [Benchmark]
    public async Task UninstallAsync()
    {
        using var package = new MemoryStream(_package, writable: false);
        await _registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false, ReplaceExisting = true }, CancellationToken.None);
        await _registry.UninstallAsync(_pluginId, new FurionUninstallOptions { RemoveData = true }, CancellationToken.None);
    }

    /// <summary>
    /// 打一个只含清单的精简插件包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>包字节</returns>
    private static byte[] BuildPackage(string pluginId)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(FurionDefaults.ManifestFileName);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(JsonSerializer.Serialize(manifest));
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// 用内存字典保存插件记录的假存储
    /// </summary>
    /// <remarks>
    /// 替掉真实落盘的插件记录存储，插件记录只活在本次进程内存里。
    /// 进程结束即全部丢失，基准不关心持久化。
    /// </remarks>
    private sealed class MemoryPluginStore : IFurionPluginStore
    {
        /// <summary>
        /// 插件记录
        /// </summary>
        private readonly ConcurrentDictionary<string, FurionPluginRecord> _records = new(StringComparer.Ordinal);

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FurionPluginRecord>>([.. _records.Values]);

        /// <inheritdoc />
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            _records[record.PluginId] = record;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            _records.TryRemove(pluginId, out _);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 不落盘的插件文件存储假实现
    /// </summary>
    /// <remarks>
    /// 替掉真实解压插件包到磁盘的存储，安装路径仍按根目录拼出来。
    /// 暂存只在内存里记一笔插件标识，不解包不写文件，卸载时连记录一起删。
    /// 备份相关方法留空，本基准不验证备份恢复。
    /// </remarks>
    private sealed class MemoryPluginStorage : IFurionPluginStorage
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
        public MemoryPluginStorage(string root) => _root = root;

        /// <inheritdoc />
        public string GetInstallPath(string pluginId) => Path.Combine(_root, pluginId);

        /// <inheritdoc />
        public string GetPendingUpgradePath(string pluginId) => Path.Combine(_root, ".pending-upgrade", pluginId);

        /// <inheritdoc />
        public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken)
        {
            _staged[pluginId] = 1;
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
        {
            _staged.TryRemove(pluginId, out _);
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
    /// 只记不装的假插件装载宿主
    /// </summary>
    /// <remarks>
    /// 替掉真实把插件程序集装进 ALC 的宿主，激活时只把插件标识记进列表。
    /// ALC 即可回收程序集加载上下文，是 .NET 装载插件 dll 的独立容器，卸载插件时整容器一起释放内存。
    /// 本基准不装载真实程序集，GetAssembly 一律返回空。
    /// </remarks>
    private sealed class BenchPluginHost : IFurionPluginHost
    {
        /// <summary>
        /// 已激活插件标识
        /// </summary>
        public List<string> Activated { get; } = [];

        /// <inheritdoc />
        public Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            Activated.Add(record.PluginId);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            Activated.Add(record.PluginId);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task DeactivateAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Assembly? GetAssembly(string pluginId) => null;

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginInfo> GetAssemblies() => [];

        /// <inheritdoc />
        public object? GetPlugin(string pluginId) => null;

        /// <inheritdoc />
        public bool IsQuarantined(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId) => null;
    }

    /// <summary>
    /// 基准用的最小 Web 宿主环境
    /// </summary>
    /// <remarks>
    /// 替掉真实 Web 宿主环境，内容根目录指向基准专用的临时目录。
    /// 文件提供器用空实现，环境名固定 Production，不读磁盘配置。
    /// </remarks>
    /// <param name="contentRootPath">内容根目录</param>
    private sealed class BenchEnvironment(string contentRootPath) : IWebHostEnvironment
    {
        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Benchmarks";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = contentRootPath;

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Production";

        /// <inheritdoc />
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string WebRootPath { get; set; } = "wwwroot";
    }
}
