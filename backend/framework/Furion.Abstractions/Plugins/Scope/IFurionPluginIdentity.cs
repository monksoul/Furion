// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Scope;

/// <summary>
/// 描述某个插件是谁的身份信息
/// </summary>
/// <remarks>
/// 查他方身份用 <see cref="IFurionPluginIdentityProvider.Get"/>。
/// </remarks>
public interface IFurionPluginIdentity
{
    /// <summary>
    /// 插件标识
    /// </summary>
    string PluginId { get; }

    /// <summary>
    /// 端点挂载槽位
    /// </summary>
    FurionPluginMountSlot Mount { get; }

    /// <summary>
    /// 前端静态资源子路径
    /// </summary>
    /// <remarks>
    /// 空表示前端静态资源挂在公开前缀根下。
    /// </remarks>
    string? BasePath { get; }

    /// <summary>
    /// 后端公开前缀
    /// </summary>
    /// <remarks>
    /// 本插件后端路径根，如 /furion/my-plugin。
    /// 根前端槽为 /。
    /// 不含前端静态资源子路径。
    /// </remarks>
    string PublicPrefix { get; }

    /// <summary>
    /// 前端静态资源前缀
    /// </summary>
    /// <remarks>
    /// 普通插件为后端公开前缀加前端静态资源子路径，根前端槽与管理槽不加。
    /// </remarks>
    string FrontendPrefix => Mount is not FurionPluginMountSlot.Plugin || string.IsNullOrEmpty(BasePath)
        ? PublicPrefix
        : PublicPrefix.TrimEnd('/') + "/" + BasePath.Trim('/');

    /// <summary>
    /// 是否已安装
    /// </summary>
    bool IsInstalled { get; }

    /// <summary>
    /// 插件清单
    /// </summary>
    /// <remarks>
    /// 未安装时为空。
    /// </remarks>
    FurionPluginManifest? Manifest { get; }
}
