// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件重载完成事件
/// </summary>
/// <remarks>
/// 插件重新激活成功后发布。
/// </remarks>
/// <param name="pluginId">插件标识</param>
/// <param name="version">插件版本</param>
public sealed class FurionPluginReloadedEvent(string pluginId, string version) : FurionPluginEvent(pluginId)
{
    /// <summary>
    /// 插件版本
    /// </summary>
    public string Version { get; init; } = version;
}
