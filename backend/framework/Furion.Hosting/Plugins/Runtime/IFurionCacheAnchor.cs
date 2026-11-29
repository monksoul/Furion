// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 宿主侧插件类型缓存锚点
/// </summary>
/// <remarks>
/// 由宿主或平台扩展在宿主根容器注册，插件卸载时调用。
/// 普通插件容器注册不生效。
/// 插件自己的缓存由插件停用时清理。
/// </remarks>
public interface IFurionCacheAnchor
{
    /// <summary>
    /// 释放缓存中归属被卸载插件的条目
    /// </summary>
    /// <remarks>
    /// 只清被卸载插件的条目，保留宿主和其他插件的条目。
    /// 清理失败不要抛出异常。
    /// </remarks>
    /// <param name="context">缓存失效上下文</param>
    void Evict(FurionCacheEvictionContext context);
}
