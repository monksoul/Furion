// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Feeds;
using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Packaging;
using System.Buffers;
using System.Net;
using System.Security.Cryptography;

namespace Furion.Tool;

/// <summary>
/// 读取插件源并下载插件包
/// </summary>
/// <remarks>
/// 源可以是 HTTP 索引地址，也可以是存放 <c>.fpkg</c> 文件的本地文件夹。
/// 包先写入临时文件，清单与摘要校验通过后再替换目标文件。
/// </remarks>
internal sealed class FurionFeedClient
{
    /// <summary>
    /// 单个插件包字节上限，512 MiB
    /// </summary>
    private const long MaxPackageBytes = 512L * 1024 * 1024;

    /// <summary>
    /// 本地源最多扫描的包文件数
    /// </summary>
    private const int MaxLocalFiles = 2000;

    /// <summary>
    /// 单次下载与 JSON 读取共用的 HTTP 客户端
    /// </summary>
    private static readonly HttpClient s_httpClient = CreateHttpClient();

    /// <summary>
    /// 源位置文本
    /// </summary>
    private readonly string _location;

    /// <summary>
    /// HTTP 索引地址，本地源时为空
    /// </summary>
    private readonly Uri? _indexUri;

    /// <summary>
    /// 本地源文件夹，HTTP 源时为空
    /// </summary>
    private readonly string? _localDirectory;

    /// <summary>
    /// 源位置文本
    /// </summary>
    public string Location => _location;

    /// <summary>
    /// 初始化插件源客户端
    /// </summary>
    /// <param name="location">源位置文本</param>
    /// <param name="indexUri">HTTP 索引地址</param>
    /// <param name="localDirectory">本地源文件夹</param>
    private FurionFeedClient(string location, Uri? indexUri, string? localDirectory)
    {
        _location = location;
        _indexUri = indexUri;
        _localDirectory = localDirectory;
    }

    /// <summary>
    /// 尝试创建插件源客户端
    /// </summary>
    /// <param name="location">HTTP 索引地址或本地文件夹</param>
    /// <param name="client">创建成功的客户端</param>
    /// <param name="error">失败原因</param>
    /// <returns>源位置格式合法返回真</returns>
    public static bool TryCreate(string location, out FurionFeedClient? client, out string error)
    {
        client = null;
        error = string.Empty;
        var trimmed = location?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 2048)
        {
            error = "The feed source location must contain 1 to 2048 characters.";
            return false;
        }

        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
                || !FurionPluginFeedProtocol.IsHttp(uri))
            {
                error = "The HTTP feed source must be an absolute http:// or https:// URL.";
                return false;
            }

            client = new FurionFeedClient(uri.AbsoluteUri, uri, null);
            return true;
        }

        if (trimmed.Contains("://", StringComparison.Ordinal))
        {
            error = "The feed source must be an http:// or https:// index URL or a local folder.";
            return false;
        }

        try
        {
            var fullPath = Path.GetFullPath(trimmed);
            client = new FurionFeedClient(fullPath, null, fullPath);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "The local feed folder path is invalid: " + exception.Message;
            return false;
        }
    }

    /// <summary>
    /// 在源里查找插件版本
    /// </summary>
    /// <remarks>
    /// 未指定版本时取最高语义化版本。
    /// HTTP 源跳过已下架版本。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">指定版本，空时取最高版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>解析到的插件版本信息</returns>
    /// <exception cref="FurionPluginFeedException">源不可用、包不存在或包信息非法时抛出</exception>
    public Task<Resolution> ResolveAsync(string pluginId, string? version, CancellationToken cancellationToken) =>
        _localDirectory is not null
            ? Task.FromResult(ResolveLocal(pluginId, version))
            : ResolveHttpAsync(pluginId, version, cancellationToken);

    /// <summary>
    /// 把解析到的插件包下载到目标文件
    /// </summary>
    /// <remarks>
    /// 目标文件只在全部校验通过后替换，失败时保留原文件。
    /// </remarks>
    /// <param name="resolution">源里的插件版本信息</param>
    /// <param name="destinationPath">目标文件完整路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入文件的插件包信息</returns>
    /// <exception cref="FurionPluginFeedException">读取、下载或写入失败，摘要不符或包内容非法时抛出</exception>
    public async Task<StoredPackage> MaterializeAsync(Resolution resolution, string destinationPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var fullPath = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(fullPath) ?? throw new IOException("The destination path has no parent directory.");
        var tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            if (resolution.LocalPackagePath is not null)
            {
                await CopyLocalAsync(resolution.LocalPackagePath, tempPath, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await DownloadAsync(resolution, tempPath, cancellationToken).ConfigureAwait(false);
            }

            EnsureManifestMatches(tempPath, resolution.PluginId, resolution.Version);
            var hash = await ComputeFileHashAsync(tempPath, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(resolution.Sha256)
                && !string.Equals(hash, resolution.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                    $"The package '{resolution.PluginId}' {resolution.Version} does not match its declared SHA-256 digest.");
            }

            var length = new FileInfo(tempPath).Length;
            File.Move(tempPath, fullPath, overwrite: true);
            return new StoredPackage(resolution.PluginId, resolution.Version, fullPath, length, hash);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch (FurionPluginFeedException)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempPath);
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                "The plugin package could not be written to '" + fullPath + "'.", exception);
        }
    }

    /// <summary>
    /// 把插件源异常映射成命令行失败输出
    /// </summary>
    /// <param name="command">当前子命令名</param>
    /// <param name="exception">插件源异常</param>
    /// <returns>进程退出码</returns>
    public static int ReportFailure(string command, FurionPluginFeedException exception)
    {
        var remediation = exception.Code switch
        {
            FurionDefaults.PluginFeedInvalidSourceCode => "Pass an http(s) feed index URL or an existing local folder that contains .fpkg files.",
            FurionDefaults.PluginFeedPackageNotFoundCode => "Check the plugin id and version, or search the feed before retrying.",
            FurionDefaults.PluginFeedPackageInvalidCode => "Use a package that matches the feed metadata and its declared digest.",
            FurionDefaults.PluginFeedProtocolInvalidCode => "Point --source at a feed that implements the Furion plugin feed protocol version 1.",
            _ => "Check the feed address and network connection, then retry."
        };
        CliOutput.WriteFailure(command, new CliFailure(exception.Code, exception.Message, remediation));
        return exception.Code == FurionDefaults.PluginFeedInvalidSourceCode
            ? CliExitCodes.UsageError
            : CliExitCodes.IOError;
    }

    /// <summary>
    /// 从 HTTP 源查找插件版本
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">指定版本，空时取最高版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>解析到的插件版本信息</returns>
    /// <exception cref="FurionPluginFeedException">源不可达、协议非法、包不存在或已下架时抛出</exception>
    private async Task<Resolution> ResolveHttpAsync(string pluginId, string? version, CancellationToken cancellationToken)
    {
        var indexUri = _indexUri!;
        var indexJson = await GetJsonAsync(indexUri, FurionPluginFeedProtocol.MaxIndexBytes, cancellationToken).ConfigureAwait(false);
        var index = FurionPluginFeedProtocol.ParseIndex(indexJson, indexUri);
        if (!Uri.TryCreate(index.SearchTemplate, UriKind.Absolute, out var searchUri) || !FurionPluginFeedProtocol.IsHttp(searchUri))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedProtocolInvalidCode,
                "The feed search resource is not an HTTP or HTTPS address.");
        }

        var search = FurionPluginFeedProtocol.BuildSearchUri(searchUri, pluginId, includePrerelease: true);
        var searchJson = await GetJsonAsync(search, FurionPluginFeedProtocol.MaxDocumentBytes, cancellationToken).ConfigureAwait(false);
        var descriptor = new FurionPluginFeedSource("cli", "CLI source", "http", _location, true);
        var packages = FurionPluginFeedProtocol.ParseSearch(searchJson, descriptor, indexUri);
        var package = packages.FirstOrDefault(candidate => string.Equals(candidate.PluginId, pluginId, StringComparison.Ordinal))
            ?? throw PackageNotFound(pluginId, version);
        var selected = SelectVersion(package, pluginId, version);
        if (selected.Yanked)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                $"The package '{pluginId}' {selected.Version} is yanked.");
        }

        if (selected.SizeBytes > MaxPackageBytes)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                $"The package '{pluginId}' {selected.Version} exceeds the allowed size.");
        }

        var downloadUri = FurionPluginFeedProtocol.ExpandTemplate(index.DownloadTemplate, pluginId, selected.Version);
        return new Resolution(pluginId, selected.Version, selected.Sha256, selected.SizeBytes, downloadUri, null);
    }

    /// <summary>
    /// 从本地源查找插件版本
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">指定版本，空时取最高版本</param>
    /// <returns>解析到的插件版本信息</returns>
    /// <exception cref="FurionPluginFeedException">本地源目录不可读或包不存在时抛出</exception>
    private Resolution ResolveLocal(string pluginId, string? version)
    {
        var directory = _localDirectory!;
        if (!Directory.Exists(directory))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedInvalidSourceCode,
                $"The local feed folder does not exist: '{directory}'.");
        }

        string[] files;
        try
        {
            files = Directory.EnumerateFiles(directory, "*" + FurionDefaults.PluginPackageExtension, SearchOption.TopDirectoryOnly)
                .Take(MaxLocalFiles)
                .OrderBy(static path => path, StringComparer.Ordinal)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                "The local feed folder could not be read.", exception);
        }

        var packages = new Dictionary<(string Id, string Version), (string Path, long Size)>();
        foreach (var file in files)
        {
            var manifest = TryReadManifest(file, out var size);
            if (manifest is null || !FurionPluginIds.IsValid(manifest.Id))
            {
                continue;
            }

            packages.TryAdd((manifest.Id, manifest.Version), (file, size));
        }

        var versions = packages.Keys
            .Where(key => string.Equals(key.Id, pluginId, StringComparison.Ordinal))
            .Select(static key => key.Version)
            .ToArray();
        if (versions.Length == 0)
        {
            throw PackageNotFound(pluginId, version);
        }

        string selected;
        if (!string.IsNullOrWhiteSpace(version))
        {
            selected = versions.FirstOrDefault(candidate => string.Equals(candidate, version, StringComparison.Ordinal))
                ?? throw PackageNotFound(pluginId, version);
        }
        else
        {
            selected = versions
                .OrderByDescending(static candidate => FurionSemanticVersion.Parse(candidate))
                .ThenByDescending(static candidate => candidate, StringComparer.Ordinal)
                .First();
        }

        var (path, length) = packages[(pluginId, selected)];
        return new Resolution(pluginId, selected, null, length, null, path);
    }

    /// <summary>
    /// 在包的版本列表里选出目标版本
    /// </summary>
    /// <param name="package">源里的包</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">指定版本，空时取未下架的最高版本</param>
    /// <returns>选中的版本</returns>
    /// <exception cref="FurionPluginFeedException">源没有目标版本时抛出</exception>
    private static FurionPluginFeedVersion SelectVersion(FurionPluginFeedPackage package, string pluginId, string? version)
    {
        if (!string.IsNullOrWhiteSpace(version))
        {
            return package.Versions.FirstOrDefault(candidate => string.Equals(candidate.Version, version, StringComparison.Ordinal))
                ?? throw PackageNotFound(pluginId, version);
        }

        return package.Versions.FirstOrDefault(static candidate => !candidate.Yanked)
            ?? throw PackageNotFound(pluginId, version);
    }

    /// <summary>
    /// 尝试读取本地包文件里的清单
    /// </summary>
    /// <param name="file">包文件路径</param>
    /// <param name="size">包文件字节数</param>
    /// <returns>清单，文件不可读或非法时为空</returns>
    private static FurionPluginManifest? TryReadManifest(string file, out long size)
    {
        size = 0;
        try
        {
            var info = new FileInfo(file);
            if (info.Length is <= 0 or > MaxPackageBytes)
            {
                return null;
            }

            size = info.Length;
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            return FurionPluginPackageManifestReader.ReadManifest(stream);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FurionPluginPackageException)
        {
            return null;
        }
    }

    /// <summary>
    /// 把本地包文件复制到目标路径
    /// </summary>
    /// <param name="sourcePath">源文件路径</param>
    /// <param name="destinationPath">目标文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginFeedException">包超过大小上限或本地文件读取失败时抛出</exception>
    private static async Task CopyLocalAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        try
        {
            await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var buffer = ArrayPool<byte>.Shared.Rent(81920);
            try
            {
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaxPackageBytes)
                    {
                        throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                            "The plugin package exceeds the allowed size.");
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FurionPluginFeedException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                "The plugin package could not be read from the local feed.", exception);
        }
    }

    /// <summary>
    /// 从 HTTP 源下载插件包
    /// </summary>
    /// <param name="resolution">解析到的插件版本信息</param>
    /// <param name="destinationPath">目标文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginFeedException">下载地址缺失、下载失败或包超过大小上限时抛出</exception>
    private static async Task DownloadAsync(Resolution resolution, string destinationPath, CancellationToken cancellationToken)
    {
        var uri = resolution.DownloadUri ?? throw new FurionPluginFeedException(FurionDefaults.PluginFeedProtocolInvalidCode,
            "The feed did not provide a download address for the selected package.");
        try
        {
            using var response = await s_httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var code = response.StatusCode == HttpStatusCode.NotFound
                    ? FurionDefaults.PluginFeedPackageNotFoundCode
                    : FurionDefaults.PluginFeedUnreachableCode;
                throw new FurionPluginFeedException(code,
                    $"The plugin package download returned HTTP {(int)response.StatusCode}.");
            }

            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var destination = new FileStream(destinationPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var buffer = ArrayPool<byte>.Shared.Rent(81920);
            try
            {
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaxPackageBytes)
                    {
                        throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                            $"The package '{resolution.PluginId}' {resolution.Version} exceeds the allowed size.");
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FurionPluginFeedException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                "The plugin package could not be downloaded.", exception);
        }
    }

    /// <summary>
    /// 读取并校验包内清单
    /// </summary>
    /// <param name="packagePath">包文件路径</param>
    /// <param name="pluginId">期望插件标识</param>
    /// <param name="version">期望版本号</param>
    /// <exception cref="FurionPluginFeedException">包不是合法插件包或清单不符时抛出</exception>
    private static void EnsureManifestMatches(string packagePath, string pluginId, string version)
    {
        FurionPluginManifest manifest;
        try
        {
            using var stream = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            manifest = FurionPluginPackageManifestReader.ReadManifest(stream);
        }
        catch (Exception exception) when (exception is IOException or FurionPluginPackageException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                "The downloaded file is not a valid plugin package.", exception);
        }

        if (!string.Equals(manifest.Id, pluginId, StringComparison.Ordinal)
            || !string.Equals(manifest.Version, version, StringComparison.Ordinal))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode,
                $"The downloaded package declares '{manifest.Id}' {manifest.Version} instead of '{pluginId}' {version}.");
        }
    }

    /// <summary>
    /// 计算文件 SHA-256 摘要
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>大写十六进制摘要</returns>
    private static async Task<string> ComputeFileHashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    /// <summary>
    /// 读取有界的 JSON 文档
    /// </summary>
    /// <param name="uri">文档地址</param>
    /// <param name="maxBytes">最大字节数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文档字节</returns>
    /// <exception cref="FurionPluginFeedException">请求失败或文档超过大小上限时抛出</exception>
    private static async Task<byte[]> GetJsonAsync(Uri uri, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await s_httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                    $"The feed request to '{uri.GetLeftPart(UriPartial.Path)}' returned HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var buffer = ArrayPool<byte>.Shared.Rent(8192);
            try
            {
                using var memory = new MemoryStream();
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (memory.Length + read > maxBytes)
                    {
                        throw new FurionPluginFeedException(FurionDefaults.PluginFeedProtocolInvalidCode,
                            "The feed document exceeds the allowed size.");
                    }

                    memory.Write(buffer, 0, read);
                }

                return memory.ToArray();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FurionPluginFeedException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode,
                "The feed source could not be reached.", exception);
        }
    }

    /// <summary>
    /// 创建 HTTP 客户端
    /// </summary>
    /// <returns>跟随最多 5 次重定向的客户端</returns>
    private static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
    {
        MaxAutomaticRedirections = 5,
        AutomaticDecompression = DecompressionMethods.All
    })
    {
        Timeout = TimeSpan.FromSeconds(100)
    };

    /// <summary>
    /// 构造包不存在异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">指定版本，空时不带版本</param>
    /// <returns>包不存在异常</returns>
    private static FurionPluginFeedException PackageNotFound(string pluginId, string? version) =>
        new(FurionDefaults.PluginFeedPackageNotFoundCode,
            string.IsNullOrWhiteSpace(version)
                ? $"The feed does not provide plugin '{pluginId}'."
                : $"The feed does not provide plugin '{pluginId}' version {version}.");

    /// <summary>
    /// 删除临时文件，失败时忽略
    /// </summary>
    /// <param name="path">文件路径</param>
    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 源里的插件版本信息
    /// </summary>
    /// <param name="PluginId">插件标识</param>
    /// <param name="Version">版本号</param>
    /// <param name="Sha256">源声明的摘要，未知时为空</param>
    /// <param name="SizeBytes">源声明的字节数，未知时为零</param>
    /// <param name="DownloadUri">HTTP 下载地址，本地源时为空</param>
    /// <param name="LocalPackagePath">本地包文件，HTTP 源时为空</param>
    internal sealed record Resolution(
        string PluginId,
        string Version,
        string? Sha256,
        long SizeBytes,
        Uri? DownloadUri,
        string? LocalPackagePath);

    /// <summary>
    /// 已写入目标文件的插件包信息
    /// </summary>
    /// <param name="PluginId">插件标识</param>
    /// <param name="Version">版本号</param>
    /// <param name="Path">目标文件完整路径</param>
    /// <param name="SizeBytes">文件字节数</param>
    /// <param name="Sha256">文件 SHA-256 摘要</param>
    internal sealed record StoredPackage(string PluginId, string Version, string Path, long SizeBytes, string Sha256);
}
