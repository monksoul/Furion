// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 按插件标识查询插件身份的提供器
/// </summary>
/// <remarks>
/// 宿主侧实现可查任意插件标识的身份。
/// 插件容器内的实现只能查本插件的身份。
/// </remarks>
public interface IFurionPluginIdentityProvider
{
    /// <summary>
    /// 获取指定插件的身份
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件身份</returns>
    /// <exception cref="ArgumentNullException">插件标识为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionException">插件容器内查询其他插件时抛出</exception>
    IFurionPluginIdentity Get(string pluginId);
}
