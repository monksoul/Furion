// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件前端资源声明
/// </summary>
/// <remarks>
/// 纯前端插件必须声明。
/// 非进程型插件挂到宿主根地址或管理控制台时必须声明。
/// </remarks>
public sealed class FurionPluginFrontend
{
    /// <summary>
    /// 默认缓存策略
    /// </summary>
    /// <remarks>
    /// 交给浏览器按静态文件默认规则缓存。
    /// </remarks>
    public const string DefaultCachePolicy = "default";

    /// <summary>
    /// 禁止缓存策略
    /// </summary>
    /// <remarks>
    /// 入口与全部静态资源统一返回 <c>no-store</c>，升级后刷新立即生效。
    /// </remarks>
    public const string NoStoreCachePolicy = "no-store";

    /// <summary>
    /// 资源目录
    /// </summary>
    /// <remarks>
    /// 相对插件安装目录的路径，如 wwwroot。
    /// </remarks>
    [JsonPropertyName("path")]
    public required string Path { get; init; }

    /// <summary>
    /// 入口文件
    /// </summary>
    /// <remarks>
    /// 相对资源目录的路径，如 index.html。
    /// </remarks>
    [JsonPropertyName("entry")]
    public required string Entry { get; init; }

    /// <summary>
    /// 图标路径
    /// </summary>
    /// <remarks>
    /// 相对资源目录的路径，如 assets/icon.svg。
    /// 图标随插件包分发，不接受互联网地址。
    /// 可为空。
    /// </remarks>
    [JsonPropertyName("icon")]
    public string? Icon { get; init; }

    /// <summary>
    /// 前端静态资源子路径
    /// </summary>
    /// <remarks>
    /// 相对插件前端地址的子路径，空即插件前端根，只在插件槽生效。
    /// 插件前端地址为 /{路由前缀}/{插件标识}。
    /// 只影响前端静态文件 URL，不改变后端路由、链接生成与包内物理目录。
    /// </remarks>
    [JsonPropertyName("basePath")]
    public string? BasePath { get; init; }

    /// <summary>
    /// 前端静态资源缓存策略
    /// </summary>
    /// <remarks>
    /// 取 <c>default</c> 或 <c>no-store</c>，省略等同 <c>default</c>。
    /// <c>no-store</c> 表示入口与全部静态资源都不缓存，插件升级后刷新立即生效。
    /// 只影响本插件的前端静态文件。
    /// </remarks>
    [JsonPropertyName("cachePolicy")]
    public string? CachePolicy { get; init; }
}
