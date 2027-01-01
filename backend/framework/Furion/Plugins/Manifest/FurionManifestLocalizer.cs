// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest.Localization;
using System.Globalization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 清单多语言解析器
/// </summary>
/// <remarks>
/// 查找顺序为请求语言、进程当前语言、en、基清单。
/// 只生成展示副本，不改动基清单。
/// 覆盖文件非法时跳过并记警告，回退到能用的那一层。
/// </remarks>
internal sealed class FurionManifestLocalizer : IFurionManifestLocalizer
{
    /// <summary>
    /// 本地化结果缓存上限
    /// </summary>
    private const int MaxCacheEntries = 256;

    /// <summary>
    /// 本地化结果缓存
    /// </summary>
    private readonly ConcurrentDictionary<CacheKey, CacheEntry> _cache = new();

    /// <summary>
    /// 按安装目录缓存的覆盖文件索引
    /// </summary>
    private readonly ConcurrentDictionary<string, OverlayFileMap> _overlayMaps = new(StringComparer.Ordinal);

    /// <summary>
    /// 覆盖文件索引缓存上限
    /// </summary>
    private const int MaxOverlayMapEntries = 256;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化清单多语言解析器
    /// </summary>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    public FurionManifestLocalizer(ILogger<FurionManifestLocalizer> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 文化名非法的覆盖文件不列出。
    /// </remarks>
    /// <exception cref="ArgumentNullException">插件安装目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件安装目录为空或只含空白时抛出</exception>
    public IReadOnlyList<string> GetAvailableCultures(string installPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        if (!Directory.Exists(installPath))
        {
            return [];
        }

        var cultures = new List<string>();
        try
        {
            foreach (var culture in ReadOverlayFiles(installPath).Keys)
            {
                cultures.Add(culture.ToLowerInvariant());
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(exception, "Plugin localization directory {Directory} became unreadable while listing cultures; the base manifest is used.", installPath);
            return [];
        }

        cultures.Sort(StringComparer.Ordinal);
        return cultures;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 安装目录或覆盖文件改动后重新解析。
    /// </remarks>
    public FurionPluginManifest Resolve(string installPath, FurionPluginManifest baseManifest, string? culture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        ArgumentNullException.ThrowIfNull(baseManifest);
        var fullPath = Path.GetFullPath(installPath);
        var key = new CacheKey(fullPath, culture, baseManifest);
        var stamp = ComputeStamp(fullPath, culture);
        if (_cache.TryGetValue(key, out var cached) && cached.Stamp == stamp)
        {
            return cached.Result;
        }

        var result = ResolveCore(fullPath, baseManifest, culture);
        if (_cache.Count >= MaxCacheEntries)
        {
            _cache.Clear();
        }

        _cache[key] = new CacheEntry(stamp, result);
        return result;
    }

    /// <summary>
    /// 解析本地化清单
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="baseManifest">基清单</param>
    /// <param name="culture">请求语言</param>
    /// <returns>本地化后的清单</returns>
    private FurionPluginManifest ResolveCore(string installPath, FurionPluginManifest baseManifest, string? culture)
    {
        foreach (var candidate in BuildCandidates(culture))
        {
            var overlay = Load(installPath, baseManifest, candidate);
            if (overlay is not null)
            {
                return Merge(baseManifest, overlay);
            }
        }

        return Merge(baseManifest, new FurionManifestLocalization());
    }

    /// <summary>
    /// 计算本地化输入的变更时间戳
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="culture">请求语言</param>
    /// <returns>最后修改时间戳，读取失败时为 0</returns>
    private long ComputeStamp(string installPath, string? culture)
    {
        try
        {
            if (!Directory.Exists(installPath))
            {
                return 0;
            }

            var stamp = Directory.GetLastWriteTimeUtc(installPath).Ticks;
            stamp = Math.Max(stamp, Stamp(Path.Combine(installPath, FurionDefaults.ManifestFileName)));
            var overlays = GetOverlayMap(installPath);
            foreach (var candidate in BuildCandidates(culture))
            {
                if (overlays.Files.TryGetValue(candidate, out var overlayPath))
                {
                    stamp = Math.Max(stamp, Stamp(overlayPath));
                }
            }

            return stamp;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// 读取安装目录的覆盖文件索引
    /// </summary>
    /// <remarks>
    /// 目录变化后索引更新，文化名匹配不区分大小写。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <returns>覆盖文件索引</returns>
    private OverlayFileMap GetOverlayMap(string installPath)
    {
        long directoryStamp;
        try
        {
            directoryStamp = Directory.GetLastWriteTimeUtc(installPath).Ticks;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return OverlayFileMap.Empty;
        }

        if (_overlayMaps.TryGetValue(installPath, out var cached) && cached.DirectoryStamp == directoryStamp)
        {
            return cached;
        }

        Dictionary<string, string> files;
        try
        {
            files = ReadOverlayFiles(installPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return OverlayFileMap.Empty;
        }

        var built = new OverlayFileMap(directoryStamp, files.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        if (_overlayMaps.Count >= MaxOverlayMapEntries)
        {
            _overlayMaps.Clear();
        }

        _overlayMaps[installPath] = built;
        return built;
    }

    /// <summary>
    /// 列出安装目录根级的合法覆盖文件
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <returns>文化名到覆盖文件路径的映射</returns>
    /// <exception cref="IOException">目录读取失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">无权读取目录时抛出</exception>
    private static Dictionary<string, string> ReadOverlayFiles(string installPath)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(installPath, FurionManifestLocalizationFile.SearchPattern,
                     SearchOption.TopDirectoryOnly))
        {
            if (FurionManifestLocalizationFile.TryParse(Path.GetFileName(path), out var culture)
                && FurionManifestLocalizationParser.IsValidCultureName(culture))
            {
                files.TryAdd(culture, path);
            }
        }

        return files;
    }

    /// <summary>
    /// 定位指定语言的覆盖文件
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="culture">文化名</param>
    /// <returns>覆盖文件完整路径，不存在时为空</returns>
    private string? FindOverlayPath(string installPath, string culture) =>
        GetOverlayMap(installPath).Files.GetValueOrDefault(culture);

    /// <summary>
    /// 读取文件最后修改时间
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <returns>最后修改时间戳，读取失败时为 0</returns>
    private static long Stamp(string path)
    {
        try
        {
            return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// 列出候选语言
    /// </summary>
    /// <param name="culture">请求语言</param>
    /// <returns>去重后的候选语言</returns>
    private static List<string> BuildCandidates(string? culture)
    {
        var candidates = new List<string>();
        AddCandidate(candidates, culture);
        AddCandidate(candidates, CultureInfo.CurrentCulture.Name);
        AddCandidate(candidates, "en");
        return candidates;
    }

    /// <summary>
    /// 追加一个合法的候选语言
    /// </summary>
    /// <param name="candidates">候选语言清单</param>
    /// <param name="culture">待追加的文化名，为空或非法时跳过</param>
    private static void AddCandidate(List<string> candidates, string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture)
            || !FurionManifestLocalizationParser.IsValidCultureName(culture)
            || candidates.Contains(culture, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        candidates.Add(culture);
    }

    /// <summary>
    /// 本地化结果缓存键
    /// </summary>
    /// <param name="InstallPath">插件安装目录绝对路径</param>
    /// <param name="Culture">请求语言</param>
    /// <param name="BaseManifest">基清单实例，按引用比较</param>
    private readonly record struct CacheKey(string InstallPath, string? Culture, FurionPluginManifest BaseManifest);

    /// <summary>
    /// 本地化结果缓存项
    /// </summary>
    /// <param name="Stamp">输入失效时间戳</param>
    /// <param name="Result">本地化后的清单</param>
    private readonly record struct CacheEntry(long Stamp, FurionPluginManifest Result);

    /// <summary>
    /// 一个安装目录的覆盖文件索引
    /// </summary>
    /// <param name="DirectoryStamp">目录最后修改时间刻度</param>
    /// <param name="Files">文化名到覆盖文件路径的映射</param>
    private sealed record OverlayFileMap(long DirectoryStamp, FrozenDictionary<string, string> Files)
    {
        /// <summary>
        /// 空索引
        /// </summary>
        public static OverlayFileMap Empty { get; } = new(-1, FrozenDictionary<string, string>.Empty);
    }

    /// <summary>
    /// 加载指定文化的覆盖声明
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="baseManifest">基清单</param>
    /// <param name="culture">文化名</param>
    /// <returns>覆盖声明，无文件或解析失败时为空</returns>
    private FurionManifestLocalization? Load(string installPath, FurionPluginManifest baseManifest, string culture)
    {
        if (!FurionManifestLocalizationParser.IsValidCultureName(culture))
        {
            return null;
        }

        FurionManifestLocalization? result = null;
        var path = FindOverlayPath(installPath, culture);
        if (path is null)
        {
            return result;
        }

        try
        {
            if (new FileInfo(path).Length > FurionPluginPackageReader.MaxManifestEntryBytes)
            {
                _logger.LogWarning("Plugin localization file {File} exceeds {MaxBytes} bytes and was skipped.",
                    Path.GetFileName(path), FurionPluginPackageReader.MaxManifestEntryBytes);
                return null;
            }

            result = FurionManifestLocalizationParser.ParseLocalization(File.ReadAllText(path), culture, baseManifest);
        }
        catch (FurionPluginPackageException ex)
        {
            _logger.LogWarning(ex, "Plugin localization file {File} failed to parse and was skipped.",
                Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Plugin localization file {File} became unreadable; the base manifest is used.",
                Path.GetFileName(path));
        }

        return result;
    }

    /// <summary>
    /// 合并基清单与覆盖声明
    /// </summary>
    /// <remarks>
    /// 只合并覆盖声明里的名称、描述与端点描述。
    /// </remarks>
    /// <param name="baseManifest">基清单</param>
    /// <param name="overlay">覆盖声明</param>
    /// <returns>展示清单副本</returns>
    private static FurionPluginManifest Merge(FurionPluginManifest baseManifest, FurionManifestLocalization overlay) =>
        FurionPluginManifestCopy.Copy(
            baseManifest,
            name: overlay.Name,
            description: overlay.Description,
            mapEndpoint: endpoint =>
            {
                var overlayRoute = overlay.Endpoints.FirstOrDefault(route =>
                    route.Method.Equals(endpoint.Method, StringComparison.OrdinalIgnoreCase) &&
                    route.Path.Equals(endpoint.Path, StringComparison.OrdinalIgnoreCase));
                return FurionPluginManifestCopy.CopyEndpoint(endpoint, description: overlayRoute?.Description);
            });
}
