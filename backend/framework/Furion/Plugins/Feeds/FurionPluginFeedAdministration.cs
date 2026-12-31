// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;
using System.Security.Cryptography;

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源管理面的宿主实现
/// </summary>
/// <remarks>
/// 源清单保存在大脑数据目录。
/// HTTP 源按协议索引读取搜索结果并下载包。
/// 本地源直接扫描目录顶层的 <c>.fpkg</c> 文件。
/// </remarks>
internal sealed partial class FurionPluginFeedAdministration : IFurionPluginFeedAdministration
{
    /// <summary>
    /// HTTP 源类型
    /// </summary>
    internal const string HttpKind = "http";

    /// <summary>
    /// 本地源类型
    /// </summary>
    internal const string LocalKind = "local";

    /// <summary>
    /// 源名称最大长度
    /// </summary>
    private const int MaxNameLength = 128;

    /// <summary>
    /// 源地址最大长度
    /// </summary>
    private const int MaxLocationLength = 2048;

    /// <summary>
    /// 本地源文件数量扫描上限
    /// </summary>
    private const int MaxLocalFiles = 2000;

    /// <summary>
    /// 源清单存储
    /// </summary>
    private readonly FurionPluginFeedSourceStore _store;

    /// <summary>
    /// 源变更串行锁
    /// </summary>
    private readonly Lock _mutationSync = new();

    /// <summary>
    /// 宿主内容根
    /// </summary>
    private readonly string _contentRoot;

    /// <summary>
    /// 远程包临时目录
    /// </summary>
    private readonly string _tempDirectory;

    /// <summary>
    /// 下载客户端工厂
    /// </summary>
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// 插件包大小上限
    /// </summary>
    private readonly long _maxPackageBytes;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化源管理面
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="httpClientFactory">HTTP 客户端工厂</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟，默认空时取系统时钟</param>
    /// <exception cref="ArgumentNullException">任一依赖为空时抛出</exception>
    internal FurionPluginFeedAdministration(
        FurionOptions options,
        IHostEnvironment environment,
        IHttpClientFactory httpClientFactory,
        ILogger<FurionPluginFeedAdministration> logger,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(logger);
        _contentRoot = Path.GetFullPath(environment.ContentRootPath);
        var dataDirectory = Path.Combine(_contentRoot, options.PluginHost.DataDirectory);
        _store = new FurionPluginFeedSourceStore(dataDirectory, logger, timeProvider);
        _tempDirectory = Path.Combine(dataDirectory, "feeds", "tmp");
        _httpClientFactory = httpClientFactory;
        _maxPackageBytes = options.PluginHost.MaxPackageSizeBytes;
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginFeedSource> Sources => _store.Read();

    /// <inheritdoc />
    public FurionPluginFeedSource AddSource(string name, string location, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(name);
        var normalized = Normalize(name, location, out var id);
        lock (_mutationSync)
        {
            var sources = _store.Read().ToList();
            if (sources.Count >= FurionPluginFeedSourceStore.MaxSources)
            {
                throw InvalidSource($"At most {FurionPluginFeedSourceStore.MaxSources} feed sources are allowed.");
            }

            if (sources.Any(source => SameLocation(source.Location, normalized.Location)))
            {
                throw InvalidSource("A feed source with the same location already exists.");
            }

            var source = new FurionPluginFeedSource(id, normalized.Name, normalized.Kind, normalized.Location, enabled);
            sources.Add(source);
            _store.Write(sources);
            return source;
        }
    }

    /// <inheritdoc />
    public FurionPluginFeedSource UpdateSource(string id, string name, string location, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (_mutationSync)
        {
            var sources = _store.Read().ToList();
            var index = sources.FindIndex(source => string.Equals(source.Id, id, StringComparison.Ordinal));
            if (index < 0)
            {
                throw SourceNotFound(id);
            }

            var normalized = Normalize(name, location, out _);
            if (sources.Where((_, position) => position != index).Any(source => SameLocation(source.Location, normalized.Location)))
            {
                throw InvalidSource("A feed source with the same location already exists.");
            }

            var updated = new FurionPluginFeedSource(sources[index].Id, normalized.Name, normalized.Kind, normalized.Location, enabled);
            sources[index] = updated;
            _store.Write(sources);
            return updated;
        }
    }

    /// <inheritdoc />
    public void RemoveSource(string id)
    {
        lock (_mutationSync)
        {
            var sources = _store.Read().ToList();
            var index = sources.FindIndex(source => string.Equals(source.Id, id, StringComparison.Ordinal));
            if (index < 0)
            {
                throw SourceNotFound(id);
            }

            sources.RemoveAt(index);
            _store.Write(sources);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionPluginFeedPackage>> SearchAsync(
        string? query,
        string? sourceId = null,
        bool includePrerelease = true,
        CancellationToken cancellationToken = default)
    {
        var sources = _store.Read();
        if (!string.IsNullOrWhiteSpace(sourceId))
        {
            var selected = sources.FirstOrDefault(source => string.Equals(source.Id, sourceId, StringComparison.Ordinal))
                ?? throw SourceNotFound(sourceId);
            if (!selected.Enabled)
            {
                return [];
            }

            try
            {
                var single = await SearchSourceAsync(selected, query, includePrerelease, cancellationToken).ConfigureAwait(false);
                return SortPackages(single);
            }
            catch (Exception exception) when (exception is not FurionPluginFeedException
                && (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested))
            {
                throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                    $"The feed source '{selected.Id}' failed during search.", exception);
            }
        }

        var results = new List<FurionPluginFeedPackage>();
        foreach (var source in sources.Where(static source => source.Enabled))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                results.AddRange(await SearchSourceAsync(source, query, includePrerelease, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var code = exception is FurionPluginFeedException feed ? feed.Code : FurionDefaults.PluginFeedUnreachableCode;
                _logger.LogWarning(exception, "Feed source {SourceId} {Location} failed during search with {Code}.", source.Id, source.Location, code);
            }
        }

        return SortPackages(results);
    }

    /// <inheritdoc />
    public async Task<Stream> OpenPackageAsync(
        string sourceId,
        string pluginId,
        string version,
        CancellationToken cancellationToken = default)
    {
        var source = ResolveEnabledSource(sourceId, pluginId, version);
        return string.Equals(source.Kind, LocalKind, StringComparison.Ordinal)
            ? OpenLocalPackage(source, pluginId, version, cancellationToken)
            : await DownloadHttpPackageAsync(source, pluginId, version, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 校验版本并解析已启用的源
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <returns>已启用的源</returns>
    /// <exception cref="ArgumentNullException">插件标识或版本为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或版本为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginFeedException">版本号非法、源不存在或源已停用时抛出</exception>
    private FurionPluginFeedSource ResolveEnabledSource(string sourceId, string pluginId, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if (!FurionSemanticVersion.TryParse(version, out _))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageNotFoundCode, $"Version '{version}' is not a valid semantic version.");
        }

        var source = _store.Read().FirstOrDefault(item => string.Equals(item.Id, sourceId, StringComparison.Ordinal))
            ?? throw SourceNotFound(sourceId);
        if (!source.Enabled)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageNotFoundCode, $"The feed source '{sourceId}' is disabled.");
        }

        return source;
    }

    /// <summary>
    /// 校验并归一化源配置
    /// </summary>
    /// <param name="name">显示名称</param>
    /// <param name="location">索引地址或本地目录</param>
    /// <param name="id">生成的源标识</param>
    /// <returns>归一化后的名称、类型与位置</returns>
    /// <exception cref="FurionPluginFeedException">名称或位置不合法时抛出</exception>
    private (string Name, string Kind, string Location) Normalize(
        string name,
        string location,
        out string id)
    {
        id = Guid.NewGuid().ToString("N");
        var trimmedName = name.Trim();
        if (trimmedName.Length is 0 or > MaxNameLength)
        {
            throw InvalidSource($"The feed source name must contain 1 to {MaxNameLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(location) || location.Length > MaxLocationLength)
        {
            throw InvalidSource($"The feed source location must contain 1 to {MaxLocationLength} characters.");
        }

        var trimmedLocation = location.Trim();
        if (trimmedLocation.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || trimmedLocation.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(trimmedLocation, UriKind.Absolute, out var uri) || !FurionPluginFeedProtocol.IsHttp(uri))
            {
                throw InvalidSource("The feed index address is not a valid HTTP or HTTPS URL.");
            }

            return (trimmedName, HttpKind, uri.AbsoluteUri);
        }

        if (trimmedLocation.Contains("://", StringComparison.Ordinal))
        {
            throw InvalidSource("Only HTTP index addresses and local folders are supported.");
        }

        string fullPath;
        try
        {
            fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmedLocation, _contentRoot));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedInvalidSourceCode, "The local feed folder path is invalid.", exception);
        }

        if (!Directory.Exists(fullPath))
        {
            throw InvalidSource("The local feed folder does not exist.");
        }

        return (trimmedName, LocalKind, fullPath);
    }

    /// <summary>
    /// 判断两个源地址是否相同
    /// </summary>
    /// <param name="left">左侧地址</param>
    /// <param name="right">右侧地址</param>
    /// <returns>相同返回真</returns>
    private static bool SameLocation(string left, string right) =>
        string.Equals(left, right, FurionPluginPaths.PathComparison);

    /// <summary>
    /// 搜索单个源
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="query">搜索词</param>
    /// <param name="includePrerelease">是否包含预发布版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>匹配的包清单</returns>
    private Task<IReadOnlyList<FurionPluginFeedPackage>> SearchSourceAsync(
        FurionPluginFeedSource source,
        string? query,
        bool includePrerelease,
        CancellationToken cancellationToken) =>
        string.Equals(source.Kind, LocalKind, StringComparison.Ordinal)
            ? Task.FromResult(SearchLocal(source, query, includePrerelease, cancellationToken))
            : SearchHttpAsync(source, query, includePrerelease, cancellationToken);

    /// <summary>
    /// 解析源的索引地址
    /// </summary>
    /// <param name="source">源</param>
    /// <returns>索引绝对地址</returns>
    /// <exception cref="FurionPluginFeedException">源位置不是有效 HTTP 或 HTTPS 地址时抛出</exception>
    private static Uri ParseIndexUri(FurionPluginFeedSource source) =>
        Uri.TryCreate(source.Location, UriKind.Absolute, out var indexUri) && FurionPluginFeedProtocol.IsHttp(indexUri)
            ? indexUri
            : throw InvalidSource($"The feed source '{source.Id}' has an invalid index address.");

    /// <summary>
    /// 搜索 HTTP 源
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="query">搜索词</param>
    /// <param name="includePrerelease">是否包含预发布版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>匹配的包清单</returns>
    private async Task<IReadOnlyList<FurionPluginFeedPackage>> SearchHttpAsync(
        FurionPluginFeedSource source,
        string? query,
        bool includePrerelease,
        CancellationToken cancellationToken)
    {
        var indexUri = ParseIndexUri(source);
        var index = await GetIndexAsync(indexUri, cancellationToken).ConfigureAwait(false);
        if (!Uri.TryCreate(index.SearchTemplate, UriKind.Absolute, out var searchUri) || !FurionPluginFeedProtocol.IsHttp(searchUri))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedProtocolInvalidCode, "The feed search resource is not an HTTP or HTTPS address.");
        }

        var uri = FurionPluginFeedProtocol.BuildSearchUri(searchUri, query, includePrerelease);
        var json = await GetJsonAsync(uri, FurionPluginFeedProtocol.MaxDocumentBytes, cancellationToken).ConfigureAwait(false);
        return FurionPluginFeedProtocol.ParseSearch(json, source, indexUri)
            .Select(package => FilterVersions(package, includePrerelease))
            .Where(static package => package is not null)
            .Select(static package => package!)
            .ToArray();
    }

    /// <summary>
    /// 扫描本地源
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="query">搜索词</param>
    /// <param name="includePrerelease">是否包含预发布版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>匹配的包清单</returns>
    private IReadOnlyList<FurionPluginFeedPackage> SearchLocal(
        FurionPluginFeedSource source,
        string? query,
        bool includePrerelease,
        CancellationToken cancellationToken)
    {
        var scan = ScanLocal(source, cancellationToken);
        var trimmedQuery = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        return scan.Packages
            .Where(package => trimmedQuery is null || MatchesQuery(package, trimmedQuery))
            .Select(package => FilterVersions(package, includePrerelease))
            .Where(static package => package is not null)
            .Select(static package => package!)
            .ToArray();
    }

    /// <summary>
    /// 扫描本地目录里的插件包
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>扫描结果</returns>
    private LocalScan ScanLocal(FurionPluginFeedSource source, CancellationToken cancellationToken)
    {
        var files = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(source.Location, "*" + FurionDefaults.PluginPackageExtension, SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (files.Count >= MaxLocalFiles)
                {
                    break;
                }

                files.Add(file);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode, "The local feed folder could not be read.", exception);
        }

        files.Sort(StringComparer.Ordinal);
        var groups = new Dictionary<string, LocalPackage>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var manifest = TryReadManifest(file);
            if (manifest is null || !FurionPluginIds.IsValid(manifest.Id))
            {
                continue;
            }

            if (!groups.TryGetValue(manifest.Id, out var group))
            {
                group = new LocalPackage(manifest.Id);
                groups.Add(manifest.Id, group);
            }

            if (group.Files.ContainsKey(manifest.Version))
            {
                continue;
            }

            long size;
            DateTimeOffset publishedAtUtc;
            try
            {
                var info = new FileInfo(file);
                size = info.Length;
                publishedAtUtc = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (size <= 0 || size > _maxPackageBytes)
            {
                continue;
            }

            group.Files.Add(manifest.Version, new LocalVersionFile(manifest, file, size, publishedAtUtc));
        }

        var packages = new List<FurionPluginFeedPackage>();
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in groups.Values)
        {
            var versions = group.Files.Values
                .Select(static file => new FurionPluginFeedVersion(
                    file.Manifest.Version,
                    file.PublishedAtUtc,
                    null,
                    file.Size,
                    false,
                    file.Manifest.TargetFurionVersion,
                    file.Manifest.Signature is not null,
                    file.Manifest.Signature?.Signer))
                .ToArray();
            var ordered = FurionPluginFeedVersionOrdering.OrderDescending(versions);
            var latest = ordered.FirstOrDefault();
            if (latest is null)
            {
                continue;
            }

            var latestManifest = group.Files[latest.Version].Manifest;
            packages.Add(new FurionPluginFeedPackage(
                source.Id,
                source.Name,
                group.PluginId,
                latestManifest.Name,
                latestManifest.Description,
                latestManifest.Author,
                latestManifest.License,
                latestManifest.Tags,
                latest.Version,
                ordered,
                null,
                latestManifest.Homepage,
                latestManifest.Company,
                latestManifest.Repository,
                FurionPluginFeedIconReader.TryResolve(latestManifest.Icon, out _, out _)));
            foreach (var version in ordered)
            {
                paths[group.PluginId + "\n" + version.Version] = group.Files[version.Version].Path;
            }
        }

        packages.Sort(static (left, right) => string.CompareOrdinal(left.PluginId, right.PluginId));
        return new LocalScan(packages, paths);
    }

    /// <summary>
    /// 尝试读取包内清单
    /// </summary>
    /// <param name="file">包文件路径</param>
    /// <returns>清单，读取失败时为空</returns>
    private FurionPluginManifest? TryReadManifest(string file)
    {
        try
        {
            var info = new FileInfo(file);
            if (info.Length <= 0 || info.Length > _maxPackageBytes)
            {
                return null;
            }

            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            return FurionPluginPackageReader.ReadManifest(stream);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FurionPluginPackageException)
        {
            _logger.LogWarning(exception, "The local feed file {File} is not a readable plugin package and is skipped.", file);
            return null;
        }
    }

    /// <summary>
    /// 打开本地包文件
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>回到起点的包文件流</returns>
    private Stream OpenLocalPackage(FurionPluginFeedSource source, string pluginId, string version, CancellationToken cancellationToken)
    {
        var scan = ScanLocal(source, cancellationToken);
        if (!scan.Paths.TryGetValue(pluginId + "\n" + version, out var path))
        {
            throw PackageNotFound(pluginId, version);
        }

        return OpenValidatedFile(path, pluginId, version);
    }

    /// <summary>
    /// 打开并校验本地包文件
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <returns>回到起点的包文件流</returns>
    /// <exception cref="FurionPluginFeedException">包大小非法或清单不符时抛出</exception>
    private FileStream OpenValidatedFile(string path, string pluginId, string version)
    {
        FileStream stream;
        try
        {
            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > _maxPackageBytes)
            {
                throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, $"The package '{pluginId}' {version} exceeds the allowed size.");
            }

            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode, "The plugin package could not be opened.", exception);
        }

        try
        {
            ValidateManifest(stream, pluginId, version);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 从 HTTP 源下载包并校验
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>临时包文件流</returns>
    private async Task<Stream> DownloadHttpPackageAsync(
        FurionPluginFeedSource source,
        string pluginId,
        string version,
        CancellationToken cancellationToken)
    {
        var (index, package) = await GetHttpPackageMetadataAsync(source, pluginId, version, cancellationToken).ConfigureAwait(false);
        var entry = package.Versions.First(candidate => string.Equals(candidate.Version, version, StringComparison.Ordinal));
        if (entry.Yanked)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, $"The package '{pluginId}' {version} is yanked.");
        }

        if (entry.SizeBytes > _maxPackageBytes)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, $"The package '{pluginId}' {version} exceeds the allowed size.");
        }

        var downloadUri = FurionPluginFeedProtocol.ExpandTemplate(index.DownloadTemplate, pluginId, version);
        return await DownloadToTempAsync(downloadUri, pluginId, version, entry.Sha256, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 下载远程包到临时文件
    /// </summary>
    /// <param name="uri">下载地址</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="expectedSha256">期望摘要，空时不校验</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>回到起点的临时包文件流</returns>
    private async Task<Stream> DownloadToTempAsync(
        Uri uri,
        string pluginId,
        string version,
        string? expectedSha256,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(FurionDefaults.PluginFeedHttpClientName);
        using var response = await SendAsync(client, uri, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, uri, FurionDefaults.PluginFeedPackageNotFoundCode);
        FileStream? stream = null;
        try
        {
            Directory.CreateDirectory(_tempDirectory);
            var tempPath = Path.Combine(_tempDirectory, $"pkg-{Guid.NewGuid():N}.tmp");
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                BufferSize = 81920,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            stream = new FileStream(tempPath, options);
            var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            try
            {
                await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                var buffer = ArrayPool<byte>.Shared.Rent(81920);
                try
                {
                    long total = 0;
                    int read;
                    while ((read = await sourceStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        total += read;
                        if (total > _maxPackageBytes)
                        {
                            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, $"The package '{pluginId}' {version} exceeds the allowed size.");
                        }

                        hash.AppendData(buffer, 0, read);
                        await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                if (!string.IsNullOrWhiteSpace(expectedSha256))
                {
                    var actual = Convert.ToHexString(hash.GetHashAndReset());
                    if (!string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, $"The package '{pluginId}' {version} does not match its declared SHA-256 digest.");
                    }
                }
            }
            finally
            {
                hash.Dispose();
            }

            stream.Position = 0;
            ValidateManifest(stream, pluginId, version);
            stream.Position = 0;
            var ready = stream;
            stream = null;
            return ready;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode, "The plugin package could not be downloaded.", exception);
        }
        finally
        {
            if (stream is not null)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 校验包内清单与请求一致
    /// </summary>
    /// <param name="stream">包流</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <exception cref="FurionPluginFeedException">包不是合法插件包或清单不符时抛出</exception>
    private static void ValidateManifest(Stream stream, string pluginId, string version)
    {
        FurionPluginManifest manifest;
        try
        {
            manifest = FurionPluginPackageReader.ReadManifest(stream);
        }
        catch (FurionPluginPackageException exception)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, "The downloaded file is not a valid plugin package.", exception);
        }

        if (!string.Equals(manifest.Id, pluginId, StringComparison.Ordinal)
            || !string.Equals(manifest.Version, version, StringComparison.Ordinal))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                $"The downloaded package declares '{manifest.Id}' {manifest.Version} instead of '{pluginId}' {version}.");
        }
    }

    /// <summary>
    /// 读取并解析源索引
    /// </summary>
    /// <param name="indexUri">索引地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>解析后的索引</returns>
    private async Task<FurionPluginFeedIndex> GetIndexAsync(Uri indexUri, CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync(indexUri, FurionPluginFeedProtocol.MaxIndexBytes, cancellationToken).ConfigureAwait(false);
        return FurionPluginFeedProtocol.ParseIndex(json, indexUri);
    }

    /// <summary>
    /// 下载并读取有界的 JSON 文档
    /// </summary>
    /// <param name="uri">文档地址</param>
    /// <param name="maxBytes">最大字节数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="notFoundCode">404 响应使用的错误码，默认空，此时按不可达处理</param>
    /// <returns>文档字节</returns>
    private async Task<byte[]> GetJsonAsync(Uri uri, int maxBytes, CancellationToken cancellationToken, string? notFoundCode = null)
    {
        var client = _httpClientFactory.CreateClient(FurionDefaults.PluginFeedHttpClientName);
        using var response = await SendAsync(client, uri, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, uri, notFoundCode);
        var chunk = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            int read;
            while ((read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                {
                    throw new FurionPluginFeedException(FurionDefaults.PluginFeedProtocolInvalidCode, "The feed document exceeds the allowed size.");
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode, "The feed document could not be read.", exception);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    /// <summary>
    /// 发送 GET 请求并映射网络错误
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="uri">请求地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>HTTP 响应</returns>
    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        Uri uri,
        CancellationToken cancellationToken)
    {
        try
        {
            return await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode, "The feed source could not be reached.", exception);
        }
    }

    /// <summary>
    /// 校验 HTTP 响应状态
    /// </summary>
    /// <param name="response">HTTP 响应</param>
    /// <param name="uri">请求地址</param>
    /// <param name="notFoundCode">404 响应使用的错误码，默认空，此时按不可达处理</param>
    /// <exception cref="FurionPluginFeedException">状态码不是 2xx 时抛出</exception>
    private static void EnsureSuccess(HttpResponseMessage response, Uri uri, string? notFoundCode = null)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var code = response.StatusCode == HttpStatusCode.NotFound && notFoundCode is not null
            ? notFoundCode
            : FurionDefaults.PluginFeedUnreachableCode;
        throw new FurionPluginFeedException(code, $"The feed request to '{uri.GetLeftPart(UriPartial.Path)}' returned HTTP {(int)response.StatusCode}.");
    }

    /// <summary>
    /// 按预发布选项过滤版本
    /// </summary>
    /// <param name="package">原始包</param>
    /// <param name="includePrerelease">是否包含预发布版本</param>
    /// <returns>过滤后的包，没有可安装版本时为空</returns>
    private static FurionPluginFeedPackage? FilterVersions(FurionPluginFeedPackage package, bool includePrerelease)
    {
        var versions = includePrerelease
            ? package.Versions
            : package.Versions
                .Where(static version => FurionSemanticVersion.TryParse(version.Version, out var parsed) && string.IsNullOrEmpty(parsed.Prerelease))
                .ToArray();
        var latest = versions.FirstOrDefault(static version => !version.Yanked);
        if (latest is null)
        {
            return null;
        }

        return package with { Versions = versions, LatestVersion = latest.Version };
    }

    /// <summary>
    /// 按插件标识与源名称排序
    /// </summary>
    /// <param name="packages">包清单</param>
    /// <returns>排序后的包清单</returns>
    private static FurionPluginFeedPackage[] SortPackages(IEnumerable<FurionPluginFeedPackage> packages) =>
        packages
            .OrderBy(static package => package.PluginId, StringComparer.Ordinal)
            .ThenBy(static package => package.SourceName, StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// 判断包是否匹配搜索词
    /// </summary>
    /// <param name="package">包</param>
    /// <param name="query">搜索词</param>
    /// <returns>匹配返回真</returns>
    private static bool MatchesQuery(FurionPluginFeedPackage package, string query) =>
        package.PluginId.Contains(query, StringComparison.OrdinalIgnoreCase)
        || package.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || (package.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
        || (package.Author?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
        || package.Tags.Any(tag => tag.Contains(query, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 构造源不存在异常
    /// </summary>
    /// <param name="id">源标识</param>
    /// <returns>源不存在异常</returns>
    private static FurionPluginFeedException SourceNotFound(string id) =>
        new(FurionDefaults.PluginFeedSourceNotFoundCode, $"The feed source '{id}' does not exist.");

    /// <summary>
    /// 构造源配置非法异常
    /// </summary>
    /// <param name="message">错误消息</param>
    /// <returns>源配置非法异常</returns>
    private static FurionPluginFeedException InvalidSource(string message) =>
        new(FurionDefaults.PluginFeedInvalidSourceCode, message);

    /// <summary>
    /// 构造包不存在异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <returns>包不存在异常</returns>
    private static FurionPluginFeedException PackageNotFound(string pluginId, string version) =>
        new(FurionDefaults.PluginFeedPackageNotFoundCode, $"The feed does not provide plugin '{pluginId}' version {version}.");

    /// <summary>
    /// 本地源扫描结果
    /// </summary>
    /// <param name="Packages">包清单</param>
    /// <param name="Paths">插件标识加版本到文件路径的映射</param>
    private sealed record LocalScan(IReadOnlyList<FurionPluginFeedPackage> Packages, Dictionary<string, string> Paths);

    /// <summary>
    /// 本地源聚合中的单个插件
    /// </summary>
    /// <param name="PluginId">插件标识</param>
    private sealed record LocalPackage(string PluginId)
    {
        /// <summary>
        /// 版本到包文件的映射
        /// </summary>
        public Dictionary<string, LocalVersionFile> Files { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// 本地源里的一个包文件
    /// </summary>
    /// <param name="Manifest">包内清单</param>
    /// <param name="Path">包文件路径</param>
    /// <param name="Size">包文件字节数</param>
    /// <param name="PublishedAtUtc">版本发布时间，取文件最后写入时间</param>
    private sealed record LocalVersionFile(FurionPluginManifest Manifest, string Path, long Size, DateTimeOffset PublishedAtUtc);
}
