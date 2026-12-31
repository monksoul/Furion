// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件包源行
/// </summary>
/// <param name="Id">源标识</param>
/// <param name="Name">显示名称</param>
/// <param name="Kind">源类型，http 或 local</param>
/// <param name="Location">索引地址或本地目录</param>
/// <param name="Enabled">是否参与搜索</param>
public sealed record FurionSandboxFeedSourceRow(
    string Id,
    string Name,
    string Kind,
    string Location,
    bool Enabled);

/// <summary>
/// 新增或更新插件包源请求体
/// </summary>
/// <param name="Name">显示名称</param>
/// <param name="Location">索引地址或本地目录</param>
/// <param name="Enabled">是否参与搜索，默认真</param>
public sealed record FurionSandboxFeedSourceRequest(
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "Name must contain 1 to 128 characters.")]
    string? Name,
    [Required(ErrorMessage = "Location is required.")]
    [StringLength(2048, MinimumLength = 1, ErrorMessage = "Location must contain 1 to 2048 characters.")]
    string? Location,
    bool? Enabled = true);

/// <summary>
/// 从源安装或升级插件请求体
/// </summary>
/// <param name="PluginId">插件标识</param>
/// <param name="Version">版本号</param>
public sealed record FurionSandboxFeedPackageRequest(
    [Required(ErrorMessage = "PluginId is required.")]
    [StringLength(128, MinimumLength = 1, ErrorMessage = "PluginId must contain 1 to 128 characters.")]
    string? PluginId,
    [Required(ErrorMessage = "Version is required.")]
    [StringLength(64, MinimumLength = 1, ErrorMessage = "Version must contain 1 to 64 characters.")]
    string? Version);

/// <summary>
/// 源里的插件包版本行
/// </summary>
/// <param name="Version">版本号</param>
/// <param name="PublishedAtUtc">发布时间，未知时为空</param>
/// <param name="Sha256">包摘要，未知时为空</param>
/// <param name="SizeBytes">包字节数，未知时为零</param>
/// <param name="Yanked">是否已下架</param>
/// <param name="TargetFurionVersion">目标 Furion 版本，未知时为空</param>
/// <param name="Signed">是否带作者签名</param>
/// <param name="Signer">签名者，未知时为空</param>
public sealed record FurionSandboxFeedVersionRow(
    string Version,
    DateTimeOffset? PublishedAtUtc,
    string? Sha256,
    long SizeBytes,
    bool Yanked,
    string? TargetFurionVersion = null,
    bool Signed = false,
    string? Signer = null);

/// <summary>
/// 源里的插件包行
/// </summary>
/// <param name="SourceId">源标识</param>
/// <param name="SourceName">源名称</param>
/// <param name="PluginId">插件标识</param>
/// <param name="Name">展示名称</param>
/// <param name="Description">描述，缺失时为空</param>
/// <param name="Author">作者，缺失时为空</param>
/// <param name="License">许可证，缺失时为空</param>
/// <param name="Tags">标签</param>
/// <param name="LatestVersion">最新未下架版本</param>
/// <param name="Versions">全部版本</param>
/// <param name="IconUrl">图标地址，缺失时为空</param>
/// <param name="Homepage">主页地址，缺失时为空</param>
/// <param name="Installed">宿主是否已安装</param>
/// <param name="InstalledVersion">已安装版本，未安装时为空</param>
/// <param name="UpgradeAvailable">是否存在更高版本</param>
/// <param name="Company">所属公司，缺失时为空</param>
/// <param name="Repository">源码仓库地址，缺失时为空</param>
/// <param name="HasIcon">是否提供图标</param>
public sealed record FurionSandboxFeedPackageRow(
    string SourceId,
    string SourceName,
    string PluginId,
    string Name,
    string? Description,
    string? Author,
    string? License,
    IReadOnlyList<string> Tags,
    string LatestVersion,
    IReadOnlyList<FurionSandboxFeedVersionRow> Versions,
    string? IconUrl,
    string? Homepage,
    bool Installed,
    string? InstalledVersion,
    bool UpgradeAvailable,
    string? Company = null,
    string? Repository = null,
    bool HasIcon = false);
