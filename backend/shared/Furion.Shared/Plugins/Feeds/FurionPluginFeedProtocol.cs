// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Identity;

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源协议解析
/// </summary>
/// <remarks>
/// 只认协议版本 1。
/// 索引、搜索结果与包元数据字段名均为 camelCase。
/// 未知字段忽略，必填字段缺失或越界按协议错误拒绝。
/// </remarks>
internal static class FurionPluginFeedProtocol
{
    /// <summary>
    /// 协议版本
    /// </summary>
    internal const int Version = 1;

    /// <summary>
    /// 搜索资源类型
    /// </summary>
    internal const string SearchType = "Furion.PluginFeed.Search/1.0.0";

    /// <summary>
    /// 包元数据资源类型
    /// </summary>
    internal const string PackageType = "Furion.PluginFeed.Package/1.0.0";

    /// <summary>
    /// 包下载资源类型
    /// </summary>
    internal const string DownloadType = "Furion.PluginFeed.Download/1.0.0";

    /// <summary>
    /// 搜索请求与响应最大条目数
    /// </summary>
    internal const int MaxSearchItems = 500;

    /// <summary>
    /// 单包最大版本数
    /// </summary>
    internal const int MaxVersions = 200;

    /// <summary>
    /// 名称与描述等文本的最大长度
    /// </summary>
    internal const int MaxTextLength = 4096;

    /// <summary>
    /// 索引文档最大字节数
    /// </summary>
    internal const int MaxIndexBytes = 256 * 1024;

    /// <summary>
    /// 搜索与包元数据文档最大字节数
    /// </summary>
    internal const int MaxDocumentBytes = 4 * 1024 * 1024;

    /// <summary>
    /// 解析索引文档
    /// </summary>
    /// <param name="json">索引 JSON 字节</param>
    /// <param name="indexUri">索引地址</param>
    /// <returns>解析后的索引</returns>
    /// <exception cref="FurionPluginFeedException">协议版本或资源列表非法时抛出</exception>
    internal static FurionPluginFeedIndex ParseIndex(byte[] json, Uri indexUri)
    {
        var document = Deserialize<FeedIndexDto>(json);
        if (document.Version != Version)
        {
            throw ProtocolInvalid($"The feed index version must be {Version}.");
        }

        if (document.Resources is not { Length: > 0 } resources)
        {
            throw ProtocolInvalid("The feed index does not declare any resources.");
        }

        var search = ResolveResource(resources, SearchType, indexUri);
        var package = ResolveResource(resources, PackageType, indexUri);
        var download = ResolveResource(resources, DownloadType, indexUri);
        return new FurionPluginFeedIndex(document.Name, search, package, download);
    }

    /// <summary>
    /// 解析搜索结果
    /// </summary>
    /// <param name="json">搜索 JSON 字节</param>
    /// <param name="source">所属源</param>
    /// <param name="resourceBase">索引地址</param>
    /// <returns>解析后的包清单</returns>
    /// <exception cref="FurionPluginFeedException">搜索结果结构非法时抛出</exception>
    internal static IReadOnlyList<FurionPluginFeedPackage> ParseSearch(byte[] json, FurionPluginFeedSource source, Uri resourceBase)
    {
        var document = Deserialize<FeedSearchDto>(json);
        if (document.Items is null || document.Items.Length > MaxSearchItems)
        {
            throw ProtocolInvalid($"The search result must contain at most {MaxSearchItems} items.");
        }

        var packages = new List<FurionPluginFeedPackage>(document.Items.Length);
        foreach (var item in document.Items)
        {
            var package = MapPackage(item, source, resourceBase);
            if (package is not null)
            {
                packages.Add(package);
            }
        }

        return packages;
    }

    /// <summary>
    /// 解析单个包元数据
    /// </summary>
    /// <param name="json">包元数据 JSON 字节</param>
    /// <param name="source">所属源</param>
    /// <param name="resourceBase">索引地址</param>
    /// <param name="expectedId">期望插件标识</param>
    /// <param name="expectedVersion">期望版本</param>
    /// <returns>指定版本的包元数据</returns>
    /// <exception cref="FurionPluginFeedException">结构与期望不一致或缺少目标版本时抛出</exception>
    internal static FurionPluginFeedPackage ParsePackage(byte[] json, FurionPluginFeedSource source, Uri resourceBase, string expectedId, string expectedVersion)
    {
        var package = MapPackage(Deserialize<FeedItemDto>(json), source, resourceBase);
        if (package is null || !string.Equals(package.PluginId, expectedId, StringComparison.Ordinal))
        {
            throw ProtocolInvalid($"The package metadata does not describe plugin '{expectedId}'.");
        }

        if (!package.Versions.Any(version => string.Equals(version.Version, expectedVersion, StringComparison.Ordinal)))
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedPackageNotFoundCode,
                $"The feed does not list version {expectedVersion} of plugin '{expectedId}'.");
        }

        return package;
    }

    /// <summary>
    /// 把模板资源替换为实际地址
    /// </summary>
    /// <param name="template">资源模板</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <returns>实际下载或元数据地址</returns>
    /// <exception cref="FurionPluginFeedException">结果不是 HTTP 或 HTTPS 绝对地址时抛出</exception>
    internal static Uri ExpandTemplate(string template, string pluginId, string version)
    {
        var expanded = template
            .Replace("{id}", Uri.EscapeDataString(pluginId), StringComparison.Ordinal)
            .Replace("{version}", Uri.EscapeDataString(version), StringComparison.Ordinal);
        if (!Uri.TryCreate(expanded, UriKind.Absolute, out var uri) || !IsHttp(uri))
        {
            throw ProtocolInvalid("A feed resource template must resolve to an absolute HTTP or HTTPS address.");
        }

        return uri;
    }

    /// <summary>
    /// 向搜索地址追加查询参数
    /// </summary>
    /// <remarks>
    /// 保留搜索地址已有的查询参数，片段不参与请求。
    /// </remarks>
    /// <param name="searchUri">搜索地址</param>
    /// <param name="query">搜索词</param>
    /// <param name="includePrerelease">是否包含预发布版本</param>
    /// <returns>带查询参数的地址</returns>
    internal static Uri BuildSearchUri(Uri searchUri, string? query, bool includePrerelease)
    {
        var address = searchUri.GetLeftPart(UriPartial.Query);
        var separator = address.EndsWith('?') || address.EndsWith('&') ? string.Empty
            : address.Contains('?') ? "&" : "?";
        var url = address + separator
            + "q=" + Uri.EscapeDataString(query ?? string.Empty)
            + "&skip=0&take=" + MaxSearchItems
            + "&includePrerelease=" + (includePrerelease ? "true" : "false");
        return new Uri(url);
    }

    /// <summary>
    /// 判断地址是否为 HTTP 或 HTTPS
    /// </summary>
    /// <param name="uri">待判断地址</param>
    /// <returns>是 HTTP 或 HTTPS 返回真</returns>
    internal static bool IsHttp(Uri uri) =>
        uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
        || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 反序列化协议文档
    /// </summary>
    /// <typeparam name="T">目标类型</typeparam>
    /// <param name="json">JSON 字节</param>
    /// <returns>反序列化结果</returns>
    /// <exception cref="FurionPluginFeedException">JSON 非法或缺少对象时抛出</exception>
    private static T Deserialize<T>(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, FurionJsonSerializer.PlatformOptions)
                ?? throw ProtocolInvalid("The feed document is null.");
        }
        catch (JsonException exception)
        {
            throw new FurionPluginFeedException(FurionDefaults.PluginFeedProtocolInvalidCode,
                "The feed document is not valid JSON.", exception);
        }
    }

    /// <summary>
    /// 解析指定类型的资源地址
    /// </summary>
    /// <param name="resources">资源列表</param>
    /// <param name="type">资源类型</param>
    /// <param name="indexUri">索引地址</param>
    /// <returns>解析后的资源地址模板</returns>
    /// <exception cref="FurionPluginFeedException">缺少资源或资源地址非法时抛出</exception>
    private static string ResolveResource(FeedResourceDto[] resources, string type, Uri indexUri)
    {
        var resource = resources.FirstOrDefault(item => string.Equals(item.Type, type, StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(resource?.Id))
        {
            throw ProtocolInvalid($"The feed index is missing the resource '{type}'.");
        }

        var value = resource.Id.Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var absolute) && IsHttp(absolute))
        {
            return value;
        }

        if (value.Contains("://", StringComparison.Ordinal))
        {
            throw ProtocolInvalid($"The feed resource '{type}' must use HTTP or HTTPS.");
        }

        var prefix = indexUri.GetLeftPart(UriPartial.Authority);
        if (value.StartsWith('/'))
        {
            return prefix + value;
        }

        var indexPath = indexUri.AbsolutePath;
        var slash = indexPath.LastIndexOf('/');
        var directory = slash >= 0 ? indexPath[..(slash + 1)] : "/";
        return prefix + directory + value;
    }

    /// <summary>
    /// 把协议包对象映射为模型
    /// </summary>
    /// <param name="item">协议包对象</param>
    /// <param name="source">所属源</param>
    /// <param name="resourceBase">索引地址</param>
    /// <returns>包模型，没有可安装版本时为空</returns>
    /// <exception cref="FurionPluginFeedException">字段非法时抛出</exception>
    private static FurionPluginFeedPackage? MapPackage(FeedItemDto item, FurionPluginFeedSource source, Uri resourceBase)
    {
        if (string.IsNullOrWhiteSpace(item.Id) || !FurionPluginIds.IsValid(item.Id))
        {
            throw ProtocolInvalid("A feed package has an invalid plugin id.");
        }

        var name = item.Name;
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxTextLength)
        {
            throw ProtocolInvalid($"The package '{item.Id}' has an invalid name.");
        }

        if (item.Versions is null || item.Versions.Length > MaxVersions)
        {
            throw ProtocolInvalid($"The package '{item.Id}' must list at most {MaxVersions} versions.");
        }

        var versions = new List<FurionPluginFeedVersion>(item.Versions.Length);
        foreach (var version in item.Versions)
        {
            if (string.IsNullOrWhiteSpace(version.Version) || !FurionSemanticVersion.TryParse(version.Version, out _))
            {
                throw ProtocolInvalid($"The package '{item.Id}' contains an invalid version.");
            }

            if (versions.Any(existing => string.Equals(existing.Version, version.Version, StringComparison.Ordinal)))
            {
                continue;
            }

            if (version.SizeBytes < 0)
            {
                throw ProtocolInvalid($"The package '{item.Id}' contains a negative size for version '{version.Version}'.");
            }

            var sha256 = Text(version.Sha256);
            if (sha256 is not null && !IsSha256(sha256))
            {
                throw ProtocolInvalid($"The package '{item.Id}' contains an invalid sha256 for version '{version.Version}'.");
            }

            versions.Add(new FurionPluginFeedVersion(
                version.Version,
                version.PublishedAtUtc,
                sha256,
                version.SizeBytes,
                version.Yanked,
                Text(version.TargetFurionVersion),
                version.Signed,
                Text(version.Signer)));
        }

        var ordered = FurionPluginFeedVersionOrdering.OrderDescending(versions);
        var latest = ordered.FirstOrDefault(static version => !version.Yanked);
        if (latest is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(item.LatestVersion)
            && !string.Equals(item.LatestVersion, latest.Version, StringComparison.Ordinal))
        {
            throw ProtocolInvalid($"The package '{item.Id}' declares latestVersion '{item.LatestVersion}' but the latest version is '{latest.Version}'.");
        }

        var tags = (item.Tags ?? [])
            .Where(static tag => !string.IsNullOrWhiteSpace(tag) && tag.Length <= 64)
            .Distinct(StringComparer.Ordinal)
            .Take(32)
            .ToArray();
        var iconUrl = ResolveOptionalUrl(item.IconUrl, resourceBase);
        return new FurionPluginFeedPackage(
            source.Id,
            source.Name,
            item.Id,
            name,
            Text(item.Description),
            Text(item.Author),
            Text(item.License),
            tags,
            latest.Version,
            ordered,
            iconUrl,
            ResolveOptionalUrl(item.Homepage, resourceBase),
            Text(item.Company),
            Text(item.Repository),
            iconUrl is not null);
    }

    /// <summary>
    /// 解析可选绝对地址
    /// </summary>
    /// <param name="value">地址文本</param>
    /// <param name="resourceBase">索引地址</param>
    /// <returns>绝对 HTTP 或 HTTPS 地址，非法时为空</returns>
    private static string? ResolveOptionalUrl(string? value, Uri resourceBase)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (Uri.TryCreate(value.Trim(), UriKind.Absolute, out var absolute) && IsHttp(absolute))
        {
            return absolute.AbsoluteUri;
        }

        return Uri.TryCreate(resourceBase, value.Trim(), out var combined) && IsHttp(combined)
            ? combined.AbsoluteUri
            : null;
    }

    /// <summary>
    /// 判断文本是否为 64 位十六进制 SHA-256 摘要
    /// </summary>
    /// <param name="value">待判断文本</param>
    /// <returns>格式合法返回真</returns>
    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(static character => char.IsAsciiHexDigit(character));

    /// <summary>
    /// 截断并清理可选文本
    /// </summary>
    /// <param name="value">原始文本</param>
    /// <returns>清理后的文本，空白时为空</returns>
    private static string? Text(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > MaxTextLength ? trimmed[..MaxTextLength] : trimmed;
    }

    /// <summary>
    /// 构造协议错误异常
    /// </summary>
    /// <param name="message">错误消息</param>
    /// <returns>协议错误异常</returns>
    private static FurionPluginFeedException ProtocolInvalid(string message) =>
        new(FurionDefaults.PluginFeedProtocolInvalidCode, message);

    /// <summary>
    /// 索引文档
    /// </summary>
    /// <param name="Version">协议版本</param>
    /// <param name="Name">源名称</param>
    /// <param name="Resources">资源列表</param>
    private sealed record FeedIndexDto(int Version, string? Name, FeedResourceDto[]? Resources);

    /// <summary>
    /// 索引资源
    /// </summary>
    /// <param name="Type">资源类型</param>
    /// <param name="Id">资源地址模板</param>
    private sealed record FeedResourceDto(
        [property: JsonPropertyName("@type")] string? Type,
        [property: JsonPropertyName("@id")] string? Id);

    /// <summary>
    /// 搜索响应
    /// </summary>
    /// <param name="Items">包条目</param>
    private sealed record FeedSearchDto(FeedItemDto[]? Items);

    /// <summary>
    /// 协议包条目
    /// </summary>
    /// <param name="Id">插件标识</param>
    /// <param name="Name">展示名称</param>
    /// <param name="Description">描述</param>
    /// <param name="Author">作者</param>
    /// <param name="License">许可证</param>
    /// <param name="Tags">标签</param>
    /// <param name="LatestVersion">最新版本</param>
    /// <param name="Versions">版本列表</param>
    /// <param name="IconUrl">图标地址</param>
    /// <param name="Homepage">主页地址</param>
    /// <param name="Company">所属公司</param>
    /// <param name="Repository">源码仓库地址</param>
    private sealed record FeedItemDto(
        string? Id,
        string? Name,
        string? Description,
        string? Author,
        string? License,
        string[]? Tags,
        string? LatestVersion,
        FeedVersionDto[]? Versions,
        string? IconUrl,
        string? Homepage,
        string? Company = null,
        string? Repository = null);

    /// <summary>
    /// 协议版本条目
    /// </summary>
    /// <param name="Version">版本号</param>
    /// <param name="PublishedAtUtc">发布时间</param>
    /// <param name="Sha256">包摘要</param>
    /// <param name="SizeBytes">包字节数</param>
    /// <param name="Yanked">是否下架</param>
    /// <param name="TargetFurionVersion">目标 Furion 版本</param>
    /// <param name="Signed">是否带作者签名</param>
    /// <param name="Signer">签名者</param>
    private sealed record FeedVersionDto(
        string? Version,
        DateTimeOffset? PublishedAtUtc,
        string? Sha256,
        long SizeBytes,
        bool Yanked,
        string? TargetFurionVersion = null,
        bool Signed = false,
        string? Signer = null);
}

/// <summary>
/// 解析后的源索引
/// </summary>
/// <param name="Name">源名称</param>
/// <param name="SearchTemplate">搜索资源模板</param>
/// <param name="PackageTemplate">包元数据资源模板</param>
/// <param name="DownloadTemplate">包下载资源模板</param>
internal sealed record FurionPluginFeedIndex(
    string? Name,
    string SearchTemplate,
    string PackageTemplate,
    string DownloadTemplate);
