// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件已安装异常
/// </summary>
/// <remarks>
/// 同一个插件标识已经安装过时抛出。
/// 安装时替换重装默认开启，关闭后才会抛出。
/// </remarks>
/// <param name="pluginId">插件标识</param>
/// <param name="installedVersion">已经安装的版本</param>
public sealed class FurionPluginAlreadyInstalledException(string pluginId, string installedVersion) : FurionException(ErrorCode, $"Plugin '{pluginId}' ({installedVersion}) is already installed.")
{
    /// <summary>
    /// 插件已安装错误码
    /// </summary>
    public const string ErrorCode = "plugin.already_installed";

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; } = pluginId;

    /// <summary>
    /// 已经安装的版本
    /// </summary>
    public string InstalledVersion { get; } = installedVersion;
}
