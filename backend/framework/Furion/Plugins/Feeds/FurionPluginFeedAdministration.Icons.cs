// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源管理面的图标读取
/// </summary>
internal sealed partial class FurionPluginFeedAdministration
{
    /// <inheritdoc />
    public async Task<FurionPluginFeedIcon?> OpenIconAsync(
        string sourceId,
        string pluginId,
        string version,
        CancellationToken cancellationToken = default)
    {
        var source = ResolveEnabledSource(sourceId, pluginId, version);
        return string.Equals(source.Kind, LocalKind, StringComparison.Ordinal)
            ? await OpenLocalIconAsync(source, pluginId, version, cancellationToken).ConfigureAwait(false)
            : await OpenHttpIconAsync(source, pluginId, version, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取本地包声明的图标
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图标，未声明或不可读时为空</returns>
    private async Task<FurionPluginFeedIcon?> OpenLocalIconAsync(
        FurionPluginFeedSource source,
        string pluginId,
        string version,
        CancellationToken cancellationToken)
    {
        var scan = ScanLocal(source, cancellationToken);
        if (!scan.Paths.TryGetValue(pluginId + "\n" + version, out var path))
        {
            throw PackageNotFound(pluginId, version);
        }

        await using var stream = OpenValidatedFile(path, pluginId, version);
        stream.Position = 0;
        FurionPluginManifest manifest;
        try
        {
            manifest = FurionPluginPackageReader.ReadManifest(stream);
        }
        catch (FurionPluginPackageException exception)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageInvalidCode, "The local package is not a valid plugin package.", exception);
        }

        if (string.IsNullOrWhiteSpace(manifest.Icon))
        {
            return null;
        }

        stream.Position = 0;
        return await FurionPluginFeedIconReader.ReadAsync(stream, manifest.Icon, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 下载远程包声明的图标
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图标，未声明或不可读时为空</returns>
    private async Task<FurionPluginFeedIcon?> OpenHttpIconAsync(
        FurionPluginFeedSource source,
        string pluginId,
        string version,
        CancellationToken cancellationToken)
    {
        var (_, package) = await GetHttpPackageMetadataAsync(source, pluginId, version, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(package.IconUrl)
            || !Uri.TryCreate(package.IconUrl, UriKind.Absolute, out var iconUri)
            || !FurionPluginFeedProtocol.IsHttp(iconUri))
        {
            return null;
        }

        var client = _httpClientFactory.CreateClient(FurionDefaults.PluginFeedHttpClientName);
        using var response = await SendAsync(client, iconUri, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (!FurionPluginFeedIconReader.IsAllowedContentType(contentType))
        {
            return null;
        }

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var content = await ReadBoundedIconAsync(stream, cancellationToken).ConfigureAwait(false);
            return content is null ? null : new FurionPluginFeedIcon(content, contentType!);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedUnreachableCode, "The feed icon could not be downloaded.", exception);
        }
    }

    /// <summary>
    /// 读取有界的远程图标字节
    /// </summary>
    /// <param name="stream">响应内容流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图标字节，超限时为空</returns>
    private static async Task<byte[]?> ReadBoundedIconAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            int read;
            while ((read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > FurionPluginFeedIconReader.MaxIconBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// 读取远程包的元数据
    /// </summary>
    /// <param name="source">源</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>源索引与包元数据</returns>
    private async Task<(FurionPluginFeedIndex Index, FurionPluginFeedPackage Package)> GetHttpPackageMetadataAsync(
        FurionPluginFeedSource source,
        string pluginId,
        string version,
        CancellationToken cancellationToken)
    {
        var indexUri = ParseIndexUri(source);
        var index = await GetIndexAsync(indexUri, cancellationToken).ConfigureAwait(false);
        var metadataUri = FurionPluginFeedProtocol.ExpandTemplate(index.PackageTemplate, pluginId, version);
        var metadataJson = await GetJsonAsync(metadataUri, FurionPluginFeedProtocol.MaxDocumentBytes, cancellationToken, FurionDefaults.PluginFeedPackageNotFoundCode).ConfigureAwait(false);
        var package = FurionPluginFeedProtocol.ParsePackage(metadataJson, source, indexUri, pluginId, version);
        return (index, package);
    }
}
