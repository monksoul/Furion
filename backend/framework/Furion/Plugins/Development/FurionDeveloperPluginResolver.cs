// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using System.Security;

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件来源解析器
/// </summary>
/// <remarks>
/// 来源优先级从高到低为显式配置、环境变量、约定根目录、向上自动探测。
/// 同一插件标识保留优先级最高的一份，清单或入口不合法的候选跳过。
/// 自动探测只在开发环境或调试器附加时执行。
/// </remarks>
internal sealed class FurionDeveloperPluginResolver
{
    /// <summary>
    /// 自动探测约定根目录名
    /// </summary>
    private const string AutoDiscoveryDirectoryName = "plugins";

    /// <summary>
    /// 自动探测向上层数上限
    /// </summary>
    private const int AutoDiscoveryDepthLimit = 6;

    /// <summary>
    /// 约定输出目录形状
    /// </summary>
    /// <remarks>
    /// 只供日志使用，不参与路径构造。
    /// </remarks>
    private const string ConventionDescription =
        "plugins/{plugin-project}/bin/{Configuration}/net* or plugins/{group}/{plugin-project}/bin/{Configuration}/net*";

    /// <summary>
    /// 插件项目输出配置目录名
    /// </summary>
    /// <remarks>
    /// Debug 与 Release 输出都探测，先命中者优先。
    /// </remarks>
    private static readonly string[] s_configurationDirectoryNames = ["Debug", "Release"];

    /// <summary>
    /// 插件项目文件候选模式
    /// </summary>
    private static readonly string[] s_projectFilePatterns = ["*.csproj", "*.fsproj", "*.vbproj"];

    /// <summary>
    /// 已知非项目目录名
    /// </summary>
    /// <remarks>
    /// 扫描时整体跳过，不记日志。
    /// </remarks>
    private static readonly string[] s_knownNonProjectDirectoryNames =
        ["bin", "obj", "Properties", "artifacts", "node_modules", ".vs", ".git", "TestResults"];

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionDeveloperPluginResolver> _logger;

    /// <summary>
    /// 宿主运行时目标框架目录名
    /// </summary>
    private readonly string? _hostTargetFramework;

    /// <summary>
    /// 初始化开发模式插件来源解析器
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">大脑配置、宿主环境或日志记录器为空时抛出</exception>
    public FurionDeveloperPluginResolver(FurionOptions options, IHostEnvironment environment,
        ILogger<FurionDeveloperPluginResolver> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);
        _options = options;
        _environment = environment;
        _logger = logger;
        _hostTargetFramework = FurionPluginTargetFramework.ResolveHostTargetFramework();
    }

    /// <summary>
    /// 解析开发模式插件来源
    /// </summary>
    /// <remarks>
    /// 单项失败只记日志跳过，未预期失败整体回退生产路径，不阻断宿主启动。
    /// 无候选或全部被跳过时回退生产路径。
    /// </remarks>
    /// <returns>解析结果</returns>
    public FurionDeveloperPluginResolution Resolve()
    {
        try
        {
            return ResolveCore();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Developer plugin resolution failed unexpectedly; the production plugin paths remain in effect.");
            return new FurionDeveloperPluginResolution(FurionDeveloperPluginSource.Production, [], []);
        }
    }

    /// <summary>
    /// 执行解析
    /// </summary>
    /// <returns>解析结果</returns>
    private FurionDeveloperPluginResolution ResolveCore()
    {
        var candidates = new List<FurionDeveloperPluginCandidate>();
        AddExplicitCandidates(candidates);
        AddEnvironmentCandidates(candidates);
        AddRootCandidates(candidates);
        AddAutoDiscoveredCandidates(candidates);
        if (candidates.Count == 0)
        {
            _logger.LogDebug(
                "No developer plugin source is configured on host target framework {HostTargetFramework}; the installed plugin directory and the bundled package directory remain in effect.",
                _hostTargetFramework);
            return new FurionDeveloperPluginResolution(FurionDeveloperPluginSource.Production, [], []);
        }

        var plugins = OrderByDependencies(Arbitrate(candidates));
        if (plugins.Count == 0)
        {
            _logger.LogInformation(
                "All {CandidateCount} developer plugin candidate(s) were skipped; no developer plugin is loaded.",
                candidates.Count);
            return new FurionDeveloperPluginResolution(FurionDeveloperPluginSource.Production, [], []);
        }

        var directories = new string[plugins.Count];
        for (var index = 0; index < plugins.Count; index++)
        {
            var plugin = plugins[index];
            directories[index] = plugin.Directory;
            _logger.LogDebug(
                "Developer plugin {PluginId} version {PluginVersion} resolved from {Directory} with source {Source}.",
                plugin.PluginId, plugin.Version, plugin.Directory, plugin.Source);
        }

        var source = plugins.Min(static plugin => plugin.Source);
        _logger.LogInformation(
            "Developer plugins resolved on host target framework {HostTargetFramework}: {PluginCount} plugin(s).",
            _hostTargetFramework, plugins.Count);
        return new FurionDeveloperPluginResolution(source, directories, plugins);
    }

    /// <summary>
    /// 追加宿主显式配置的开发模式插件目录
    /// </summary>
    /// <remarks>
    /// 显式配置的目录不做目标框架判定，清单和入口程序集仍逐条校验。
    /// </remarks>
    /// <param name="candidates">候选来源清单</param>
    private void AddExplicitCandidates(List<FurionDeveloperPluginCandidate> candidates)
    {
        foreach (var directory in _options.PluginHost.DeveloperPaths ?? [])
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                continue;
            }

            candidates.Add(new FurionDeveloperPluginCandidate(directory, FurionDeveloperPluginSource.Explicit));
        }
    }

    /// <summary>
    /// 追加环境变量声明的开发模式插件目录
    /// </summary>
    /// <remarks>
    /// 读取环境变量 <see cref="FurionDefaults.DeveloperPathsVariable" />，值是多个目录，不做目标框架判定。
    /// </remarks>
    /// <param name="candidates">候选来源清单</param>
    private static void AddEnvironmentCandidates(List<FurionDeveloperPluginCandidate> candidates)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(FurionDefaults.DeveloperPathsVariable);
        if (string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return;
        }

        foreach (var directory in fromEnvironment.Split(Path.PathSeparator,
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            candidates.Add(new FurionDeveloperPluginCandidate(directory, FurionDeveloperPluginSource.Environment));
        }
    }

    /// <summary>
    /// 追加约定根目录通配扫描所得目录
    /// </summary>
    /// <param name="candidates">候选来源清单</param>
    private void AddRootCandidates(List<FurionDeveloperPluginCandidate> candidates)
    {
        var root = _options.PluginHost.DeveloperDirectory;
        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        if (!TryNormalize(root, out var normalizedRoot))
        {
            return;
        }

        if (!Directory.Exists(normalizedRoot))
        {
            _logger.LogWarning("Developer plugin root {Root} does not exist; skipped.", normalizedRoot);
            return;
        }

        AddProjectOutputCandidates(candidates, normalizedRoot, FurionDeveloperPluginSource.Root);
    }

    /// <summary>
    /// 追加自动探测到的开发插件目录
    /// </summary>
    /// <remarks>
    /// 仅在开启自动发现且处于开发环境或调试器附加时探测。
    /// 逐级向上至多 <see cref="AutoDiscoveryDepthLimit"/> 层。
    /// 约定根下找到插件后即停止向上探测。
    /// </remarks>
    /// <param name="candidates">候选来源清单</param>
    private void AddAutoDiscoveredCandidates(List<FurionDeveloperPluginCandidate> candidates)
    {
        if (!_options.PluginHost.DeveloperScanEnabled)
        {
            _logger.LogInformation(
                "Developer plugin auto discovery is disabled; the {Convention} convention directory is not scanned and only explicitly configured developer plugin sources are honored.",
                ConventionDescription);
            return;
        }

        if (!IsDevelopmentEnabled())
        {
            _logger.LogDebug(
                "Developer plugin auto discovery is skipped in environment {EnvironmentName}; the {Convention} convention directory is not scanned and the production plugin paths remain in effect.",
                _environment.EnvironmentName, ConventionDescription);
            return;
        }

        var directory = _options.PluginHost.DeveloperConventionBaseDirectory ?? AppContext.BaseDirectory;
        for (var depth = 0; depth < AutoDiscoveryDepthLimit; depth++)
        {
            var root = Path.GetFullPath(Path.Combine(directory, AutoDiscoveryDirectoryName));
            if (Directory.Exists(root))
            {
                var discovered = candidates.Count;
                AddProjectOutputCandidates(candidates, root, FurionDeveloperPluginSource.AutoDiscovery);
                if (candidates.Count > discovered)
                {
                    _logger.LogDebug(
                        "Developer plugin auto discovery stopped at {Root} with {PluginCount} plugin(s); the nearest convention root wins over ancestors.",
                        root, candidates.Count - discovered);
                    break;
                }
            }

            directory = Path.Combine(directory, "..");
        }
    }

    /// <summary>
    /// 判断是否处于开发环境或调试器附加
    /// </summary>
    /// <returns>允许自动探测时返回真</returns>
    private bool IsDevelopmentEnabled()
    {
        return _environment.IsDevelopment() || Debugger.IsAttached;
    }

    /// <summary>
    /// 追加约定根目录下全部插件项目输出目录
    /// </summary>
    /// <remarks>
    /// 只把含项目文件的目录视为插件项目，支持单层与分组两级布局。
    /// 每个项目按目标框架选出唯一输出目录。
    /// 未构建、无输出或不含清单的项目跳过，目标框架不兼容记警告。
    /// </remarks>
    /// <param name="candidates">候选来源清单</param>
    /// <param name="root">约定根目录</param>
    /// <param name="source">来源优先级</param>
    private void AddProjectOutputCandidates(List<FurionDeveloperPluginCandidate> candidates, string root,
        FurionDeveloperPluginSource source)
    {
        IEnumerable<string> firstLevelDirectories;
        try
        {
            firstLevelDirectories = Directory.EnumerateDirectories(root).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            _logger.LogWarning(ex, "Developer plugin root {Root} cannot be enumerated; skipped.", root);
            return;
        }

        foreach (var firstLevel in firstLevelDirectories)
        {
            if (IsKnownNonProjectDirectoryName(Path.GetFileName(firstLevel)))
            {
                continue;
            }

            if (ContainsProjectFile(firstLevel))
            {
                var output = SelectOutputDirectory(firstLevel);
                if (output is not null)
                {
                    candidates.Add(new FurionDeveloperPluginCandidate(output.Value.Directory, source,
                        output.Value.ManifestPath));
                }

                continue;
            }

            var groupCandidateCount = 0;
            IEnumerable<string> secondLevelDirectories;
            try
            {
                secondLevelDirectories = Directory.EnumerateDirectories(firstLevel);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
            {
                _logger.LogWarning(ex, "Developer plugin group directory {Directory} cannot be enumerated; skipped.",
                    firstLevel);
                continue;
            }

            foreach (var secondLevel in secondLevelDirectories)
            {
                if (IsKnownNonProjectDirectoryName(Path.GetFileName(secondLevel)))
                {
                    continue;
                }

                if (!ContainsProjectFile(secondLevel))
                {
                    continue;
                }

                var output = SelectOutputDirectory(secondLevel);
                if (output is not null)
                {
                    candidates.Add(new FurionDeveloperPluginCandidate(output.Value.Directory, source,
                        output.Value.ManifestPath));
                    groupCandidateCount++;
                }
            }

            if (groupCandidateCount == 0)
            {
                _logger.LogDebug(
                    "Developer plugin directory {Directory} does not contain a plugin project file; skipped.",
                    firstLevel);
            }
        }
    }

    /// <summary>
    /// 判断目录是否为已知非项目目录
    /// </summary>
    /// <param name="directoryName">目录名</param>
    /// <returns>是已知非项目目录返回真</returns>
    private static bool IsKnownNonProjectDirectoryName(string directoryName) =>
        s_knownNonProjectDirectoryNames.Contains(directoryName, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 判断目录是否含项目文件
    /// </summary>
    /// <param name="directory">目录完整路径</param>
    /// <returns>含任一项目文件返回真</returns>
    private static bool ContainsProjectFile(string directory)
    {
        try
        {
            foreach (var pattern in s_projectFilePatterns)
            {
                if (Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Any())
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return false;
        }

        return false;
    }

    /// <summary>
    /// 选择兼容宿主的目标框架输出
    /// </summary>
    /// <remarks>
    /// 优先选宿主目标框架，其次 netstandard，再次其余可装载候选。
    /// 目标框架不兼容的候选逐条记警告拒绝。
    /// 输出目录内必须有 furion-plugin.json 才算命中。
    /// </remarks>
    /// <param name="projectDirectory">插件项目目录</param>
    /// <returns>输出目录与清单路径，无命中时为空</returns>
    private (string Directory, string ManifestPath)? SelectOutputDirectory(string projectDirectory)
    {
        var outputs = new List<(string Directory, string TargetFramework)>();
        foreach (var configurationDirectoryName in s_configurationDirectoryNames)
        {
            var configurationDirectory = Path.Combine(projectDirectory, "bin", configurationDirectoryName);
            if (!Directory.Exists(configurationDirectory))
            {
                continue;
            }

            try
            {
                foreach (var outputDirectory in Directory.EnumerateDirectories(configurationDirectory))
                {
                    if (FurionPluginTargetFramework.TryParse(Path.GetFileName(outputDirectory), out var targetFramework)
                        && !outputs.Any(existing => string.Equals(existing.TargetFramework, targetFramework,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        outputs.Add((outputDirectory, targetFramework));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
            {
                _logger.LogWarning(ex,
                    "Developer plugin project {Project} has an unreadable {Configuration} output directory; it was skipped.",
                    projectDirectory, configurationDirectoryName);
            }
        }

        if (outputs.Count == 0)
        {
            _logger.LogDebug(
                "Developer plugin project {Project} has no target framework output under bin/Debug or bin/Release; skipped.",
                projectDirectory);
            return null;
        }

        foreach (var output in outputs
                     .OrderBy(output =>
                         FurionPluginTargetFramework.GetPriority(output.TargetFramework, _hostTargetFramework))
                     .ThenByDescending(output => FurionPluginTargetFramework.GetMajorVersion(output.TargetFramework)))
        {
            if (!FurionPluginTargetFramework.IsCompatible(output.TargetFramework, _hostTargetFramework))
            {
                _logger.LogWarning(
                    "Developer plugin output {Output} targets {TargetFramework} which is newer than the host runtime {HostTargetFramework}; rejected with {Code}.",
                    output.Directory, output.TargetFramework, _hostTargetFramework,
                    FurionPluginVersionException.RuntimeIncompatibleCode);
                continue;
            }

            var manifestPath = Path.Combine(output.Directory, FurionDefaults.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                continue;
            }

            return (output.Directory, manifestPath);
        }

        _logger.LogDebug("Developer plugin project {Project} has no loadable output with {ManifestFileName}; skipped.",
            projectDirectory, FurionDefaults.ManifestFileName);
        return null;
    }

    /// <summary>
    /// 按依赖顺序排列有效插件条目
    /// </summary>
    /// <remarks>
    /// 只对清单内条目排序，依赖不在清单内时跳过。
    /// 存在循环依赖时在成环处断开并记警告，全部条目照常装载。
    /// </remarks>
    /// <param name="plugins">按优先级裁决所得插件条目</param>
    /// <returns>提供者先于消费者的插件条目</returns>
    private List<FurionDeveloperPluginEntry> OrderByDependencies(List<FurionDeveloperPluginEntry> plugins)
    {
        if (plugins.Count < 2)
        {
            return plugins;
        }

        var byId = new Dictionary<string, FurionDeveloperPluginEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in plugins)
        {
            byId[plugin.PluginId] = plugin;
        }

        var ordered = new List<FurionDeveloperPluginEntry>(plugins.Count);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in plugins)
        {
            Visit(plugin);
        }

        return ordered;

        void Visit(FurionDeveloperPluginEntry plugin)
        {
            if (visited.Contains(plugin.PluginId))
            {
                return;
            }

            if (!visiting.Add(plugin.PluginId))
            {
                _logger.LogWarning(
                    "Developer plugin {PluginId} participates in a dependency cycle; the cycle is broken at this edge and every plugin is still loaded.",
                    plugin.PluginId);
                return;
            }

            foreach (var dependency in plugin.Dependencies)
            {
                if (byId.TryGetValue(dependency.Id, out var provider))
                {
                    Visit(provider);
                }
            }

            visiting.Remove(plugin.PluginId);
            visited.Add(plugin.PluginId);
            ordered.Add(plugin);
        }
    }

    /// <summary>
    /// 开发插件目录比较器
    /// </summary>
    /// <remarks>
    /// Windows 上不区分大小写，其余平台区分大小写。
    /// </remarks>
    private static readonly StringComparer s_directoryComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    /// <summary>
    /// 按优先级裁决候选来源
    /// </summary>
    /// <remarks>
    /// 重复标识保留最高优先级的一份，其余记日志跳过。
    /// </remarks>
    /// <param name="candidates">候选来源清单</param>
    /// <returns>按优先级排列的有效插件条目</returns>
    private List<FurionDeveloperPluginEntry> Arbitrate(List<FurionDeveloperPluginCandidate> candidates)
    {
        var plugins = new List<FurionDeveloperPluginEntry>();
        var directories = new HashSet<string>(s_directoryComparer);
        var pluginIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            if (!TryNormalize(candidate.Directory, out var directory))
            {
                continue;
            }

            if (!directories.Add(directory))
            {
                _logger.LogInformation(
                    "Developer plugin directory {Directory} is declared by more than one source; the first declaration wins.",
                    directory);
                continue;
            }

            if (!Directory.Exists(directory))
            {
                _logger.LogWarning("Developer plugin directory {Directory} does not exist; skipped.", directory);
                continue;
            }

            var manifestPath = candidate.ManifestPath ?? Path.Combine(directory, FurionDefaults.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                _logger.LogWarning("Developer plugin directory {Directory} has no {ManifestFileName}; skipped.",
                    directory, FurionDefaults.ManifestFileName);
                continue;
            }

            FurionPluginManifest manifest;
            try
            {
                manifest = FurionPluginManifestParser.Parse(File.ReadAllText(manifestPath));
            }
            catch (Exception ex) when (ex is FurionPluginPackageException or IOException or UnauthorizedAccessException
                                           or SecurityException)
            {
                _logger.LogWarning(ex, "Developer plugin manifest in {Directory} is unreadable or invalid; skipped.",
                    directory);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(manifest.Entry) && !File.Exists(Path.Combine(directory, manifest.Entry)))
            {
                _logger.LogWarning(
                    "Developer plugin directory {Directory} declares entry {Entry} which does not exist; skipped.",
                    directory, manifest.Entry);
                continue;
            }

            if (pluginIds.TryGetValue(manifest.Id, out var keptDirectory))
            {
                _logger.LogInformation(
                    "Developer plugin {PluginId} in {Directory} is shadowed by the higher priority directory {KeptDirectory}; skipped.",
                    manifest.Id, directory, keptDirectory);
                continue;
            }

            pluginIds[manifest.Id] = directory;
            plugins.Add(new FurionDeveloperPluginEntry(manifest.Id, manifest.Version, directory, candidate.Source,
                manifest.Dependencies));
        }

        return plugins;
    }

    /// <summary>
    /// 规范化候选目录路径
    /// </summary>
    /// <remarks>
    /// 相对路径按宿主内容根目录锚定。
    /// 非法路径只记警告跳过，不阻断宿主启动。
    /// </remarks>
    /// <param name="directory">候选目录</param>
    /// <param name="normalized">规范化绝对路径，失败时为空字符串</param>
    /// <returns>规范化成功时返回真</returns>
    private bool TryNormalize(string directory, out string normalized)
    {
        try
        {
            var rooted = Path.IsPathRooted(directory)
                ? directory
                : Path.Combine(_environment.ContentRootPath, directory);
            normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rooted));
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Developer plugin directory {Directory} is not a valid path; skipped.", directory);
            normalized = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// 开发模式插件候选
    /// </summary>
    /// <remarks>
    /// 清单路径为空时按候选目录下固定的清单文件名查找。
    /// </remarks>
    /// <param name="Directory">候选目录</param>
    /// <param name="Source">来源优先级</param>
    /// <param name="ManifestPath">清单路径，为空时按候选目录下的清单文件名解析</param>
    private sealed record FurionDeveloperPluginCandidate(
        string Directory,
        FurionDeveloperPluginSource Source,
        string? ManifestPath = null);
}
