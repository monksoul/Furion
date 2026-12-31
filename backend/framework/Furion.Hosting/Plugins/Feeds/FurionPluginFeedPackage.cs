// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Feeds;

/// <summary>
/// 源里的一个插件包版本
/// </summary>
/// <param name="Version">语义化版本</param>
/// <param name="PublishedAtUtc">发布时间，未知时为空</param>
/// <param name="Sha256">插件包 SHA-256 摘要，未知时为空</param>
/// <param name="SizeBytes">插件包字节数，未知时为零</param>
/// <param name="Yanked">是否已下架</param>
/// <param name="TargetFurionVersion">目标 Furion 版本，未知时为空</param>
/// <param name="Signed">是否带作者签名</param>
/// <param name="Signer">签名者，未知时为空</param>
public sealed record FurionPluginFeedVersion(
    string Version,
    DateTimeOffset? PublishedAtUtc,
    string? Sha256,
    long SizeBytes,
    bool Yanked,
    string? TargetFurionVersion = null,
    bool Signed = false,
    string? Signer = null);

/// <summary>
/// 源里的一个插件包
/// </summary>
/// <remarks>
/// 版本按从新到旧排列。
/// 最新版本只取未下架版本。
/// </remarks>
/// <param name="SourceId">所属源标识</param>
/// <param name="SourceName">所属源名称</param>
/// <param name="PluginId">插件标识</param>
/// <param name="Name">展示名称</param>
/// <param name="Description">功能描述，缺失时为空</param>
/// <param name="Author">作者，缺失时为空</param>
/// <param name="License">许可证标识，缺失时为空</param>
/// <param name="Tags">标签</param>
/// <param name="LatestVersion">最新未下架版本</param>
/// <param name="Versions">版本列表</param>
/// <param name="IconUrl">图标地址，缺失时为空</param>
/// <param name="Homepage">主页地址，缺失时为空</param>
/// <param name="Company">所属公司，缺失时为空</param>
/// <param name="Repository">源码仓库地址，缺失时为空</param>
/// <param name="HasIcon">是否提供图标</param>
public sealed record FurionPluginFeedPackage(
    string SourceId,
    string SourceName,
    string PluginId,
    string Name,
    string? Description,
    string? Author,
    string? License,
    IReadOnlyList<string> Tags,
    string LatestVersion,
    IReadOnlyList<FurionPluginFeedVersion> Versions,
    string? IconUrl,
    string? Homepage,
    string? Company = null,
    string? Repository = null,
    bool HasIcon = false);
