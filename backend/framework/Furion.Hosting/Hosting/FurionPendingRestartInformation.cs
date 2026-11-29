// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 待宿主重启后生效的插件操作
/// </summary>
public sealed class FurionPendingRestartInformation
{
    /// <summary>
    /// 创建待宿主重启后生效的插件操作
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="reason">操作原因标识</param>
    /// <exception cref="ArgumentException">插件标识、版本或原因标识为空或只含空白时抛出</exception>
    public FurionPendingRestartInformation(string pluginId, string version, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        PluginId = pluginId;
        Version = version;
        Reason = reason;
    }

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; init; }

    /// <summary>
    /// 插件版本
    /// </summary>
    public string Version { get; init; }

    /// <summary>
    /// 操作原因标识
    /// </summary>
    public string Reason { get; init; }
}
