// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件重载失败事件
/// </summary>
/// <remarks>
/// 插件停止或重新激活失败时发布。
/// 错误码固定为 <c>plugin.reload_failed</c>。
/// </remarks>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed class FurionPluginReloadFailedEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化插件重载失败事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="error">失败摘要</param>
    public FurionPluginReloadFailedEvent(string pluginId, string error) : base(pluginId)
    {
        Error = error;
        ErrorCode = FurionDefaults.PluginReloadFailedCode;
    }

    /// <summary>
    /// 失败摘要
    /// </summary>
    public string Error { get; init; }

    /// <inheritdoc />
    public override string? Outcome => "failed";
}
