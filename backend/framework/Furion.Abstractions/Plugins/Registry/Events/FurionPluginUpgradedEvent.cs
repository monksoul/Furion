// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件已升级事件
/// </summary>
/// <remarks>
/// 同一个插件从旧版本换成新版本后发布。
/// 首次安装发的是 <see cref="FurionPluginInstalledEvent"/>。
/// </remarks>
/// <param name="pluginId">插件标识</param>
/// <param name="fromVersion">升级前的版本</param>
/// <param name="toVersion">升级后的版本</param>
public sealed class FurionPluginUpgradedEvent(string pluginId, string fromVersion, string toVersion) : FurionPluginEvent(pluginId)
{
    /// <summary>
    /// 升级前版本
    /// </summary>
    public string FromVersion { get; init; } = fromVersion;

    /// <summary>
    /// 升级后版本
    /// </summary>
    public string ToVersion { get; init; } = toVersion;
}
