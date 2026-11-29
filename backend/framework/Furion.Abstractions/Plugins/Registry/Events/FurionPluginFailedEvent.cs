// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件失败事件
/// </summary>
/// <remarks>
/// 插件启动失败或进程型插件意外退出时发布。
/// 启动失败错误码为 <c>plugin.activation_failed</c>。
/// 进程型意外退出错误码为 <c>plugin.process_unexpected_exit</c>。
/// </remarks>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed class FurionPluginFailedEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化插件启动失败事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="error">失败摘要</param>
    public FurionPluginFailedEvent(string pluginId, string error)
        : this(pluginId, error, FurionDefaults.PluginActivationFailedCode)
    {
    }

    /// <summary>
    /// 以指定错误码初始化插件失败事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="error">失败摘要</param>
    /// <param name="errorCode">失败错误码</param>
    /// <exception cref="ArgumentException">失败错误码为空或只含空白时抛出</exception>
    public FurionPluginFailedEvent(string pluginId, string error, string errorCode) : base(pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);

        Error = error;
        ErrorCode = errorCode;
    }

    /// <summary>
    /// 失败摘要
    /// </summary>
    public string Error { get; init; }

    /// <inheritdoc />
    public override string? Outcome => "failed";
}
