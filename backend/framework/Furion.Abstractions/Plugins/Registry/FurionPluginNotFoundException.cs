// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件未安装异常
/// </summary>
/// <remarks>
/// 对没有安装过的插件执行操作时抛出。
/// </remarks>
/// <param name="pluginId">插件标识</param>
public sealed class FurionPluginNotFoundException(string pluginId) : FurionException(ErrorCode, $"Plugin '{pluginId}' is not installed.")
{
    /// <summary>
    /// 插件未安装错误码
    /// </summary>
    public const string ErrorCode = "plugin.not_found";

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; } = pluginId;
}
