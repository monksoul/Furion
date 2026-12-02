// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件激活器
/// </summary>
/// <remarks>
/// 只在开发环境或调试器附加时扫描开发插件目录。
/// 非法目录与非法清单跳过并记录警告，不阻断宿主启动。
/// 激活成功的插件只进注册中心视图，安装账本不记录开发插件。
/// </remarks>
internal sealed class FurionDeveloperPluginActivator
{
    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 插件装载宿主
    /// </summary>
    private readonly IFurionPluginHost _host;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 注册中心视图
    /// </summary>
    private readonly IFurionDeveloperPluginRegistryView _registry;

    /// <summary>
    /// 进程型插件宿主
    /// </summary>
    private readonly FurionExternalProcessHost? _externalProcessHost;

    /// <summary>
    /// 初始化开发模式插件激活器
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="host">插件装载宿主</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="registry">注册中心视图</param>
    /// <param name="externalProcessHost">进程型插件宿主，默认空，空时不激活进程型插件</param>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    public FurionDeveloperPluginActivator(
        FurionOptions options,
        IHostEnvironment environment,
        IFurionPluginHost host,
        TimeProvider timeProvider,
        ILogger logger,
        IFurionDeveloperPluginRegistryView registry,
        FurionExternalProcessHost? externalProcessHost = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(registry);
        _options = options;
        _environment = environment;
        _host = host;
        _timeProvider = timeProvider;
        _logger = logger;
        _registry = registry;
        _externalProcessHost = externalProcessHost;
    }

    /// <summary>
    /// 激活开发模式插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public async Task ActivateAsync(CancellationToken cancellationToken)
    {
        if (!IsActivationEnabled())
        {
            if (HasDirectives())
            {
                _logger.LogInformation(
                    "Developer plugin loading is disabled outside the Development environment (and without an attached debugger); configured DeveloperPaths and {Variable} are ignored in environment {EnvironmentName}.",
                    FurionDefaults.DeveloperPathsVariable,
                    _environment.EnvironmentName);
            }

            return;
        }

        var directories = ResolveDirectories();
        foreach (var fullDirectory in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(fullDirectory))
            {
                _logger.LogWarning("Developer plugin directory {Directory} does not exist; skipped.", fullDirectory);
                continue;
            }

            var manifestPath = Path.Combine(fullDirectory, FurionDefaults.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                _logger.LogWarning("Developer plugin directory {Directory} has no furion-plugin.json; skipped.", fullDirectory);
                continue;
            }

            FurionPluginManifest manifest;
            try
            {
                manifest = FurionPluginManifestParser.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is FurionPluginPackageException or JsonException or IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Developer plugin manifest in {Directory} is invalid; skipped.", fullDirectory);
                continue;
            }

            if (_registry.ContainsKnownPlugin(manifest.Id) || _host.GetAssembly(manifest.Id) is not null)
            {
                _logger.LogWarning("Developer plugin {PluginId} conflicts with an installed or already loaded plugin; skipped.", manifest.Id);
                continue;
            }

            var record = new FurionPluginRecord
            {
                PluginId = manifest.Id,
                Manifest = manifest,
                State = FurionPluginState.Enabled,
                InstallPath = fullDirectory,
                InstalledAtUtc = _timeProvider.GetUtcNow(),
                Entry = manifest.Entry
            };

            if (manifest.Shape is FurionPluginShape.Frontend)
            {
                _registry.AddDeveloperPlugin(record);
                continue;
            }

            try
            {
                if (manifest.Process is not null)
                {
                    if (_externalProcessHost is null)
                    {
                        _logger.LogWarning("Developer plugin {PluginId} is process-shaped but the external process host is unavailable; skipped.", manifest.Id);
                        continue;
                    }

                    await _externalProcessHost.ActivateAsync(record, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    FurionSharedContracts.Refresh(manifest.Id, manifest.SharedContracts, fullDirectory);
                    await _host.ActivateDeveloperAsync(record, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                FurionSharedContracts.Remove(manifest.Id);
                _logger.LogWarning(ex, "Developer plugin {PluginId} in {Directory} failed to activate; skipped.", manifest.Id, fullDirectory);
                continue;
            }

            _registry.AddDeveloperPlugin(record);
        }

        _registry.RefreshMountCaches();
    }

    /// <summary>
    /// 判断是否允许开发插件直载
    /// </summary>
    /// <returns>开发环境或调试器附加时返回真</returns>
    private bool IsActivationEnabled() => _environment.IsDevelopment() || Debugger.IsAttached;

    /// <summary>
    /// 判断是否存在显式开发插件来源指令
    /// </summary>
    /// <returns>配置了任一显式开发插件来源时返回真</returns>
    private bool HasDirectives() =>
        (_options.PluginHost.DeveloperPaths is not null && _options.PluginHost.DeveloperPaths.Any(static directory => !string.IsNullOrWhiteSpace(directory)))
        || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(FurionDefaults.DeveloperPathsVariable));

    /// <summary>
    /// 解析并去重开发插件目录
    /// </summary>
    /// <returns>规范化后的目录清单</returns>
    private List<string> ResolveDirectories()
    {
        var directories = new List<string>();
        var seenDirectories = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        void AddDirectory(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            try
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
                if (seenDirectories.Add(full))
                {
                    directories.Add(full);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                _logger.LogWarning(ex, "Developer plugin directory {Directory} is not a valid path; skipped.", directory);
            }
        }

        foreach (var directory in _options.PluginHost.DeveloperPaths ?? [])
        {
            AddDirectory(directory);
        }

        var fromEnvironment = Environment.GetEnvironmentVariable(FurionDefaults.DeveloperPathsVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            foreach (var directory in fromEnvironment.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                AddDirectory(directory);
            }
        }

        return directories;
    }
}
