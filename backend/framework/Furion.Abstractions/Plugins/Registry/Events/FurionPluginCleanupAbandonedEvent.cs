// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件残留清理放弃事件
/// </summary>
/// <remarks>
/// 残留指卸载后没有删干净的插件目录或文件。
/// 删除失败达到配置上限后发布，清扫不再重试。
/// </remarks>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed class FurionPluginCleanupAbandonedEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化残留清理放弃事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="attempts">累计尝试次数</param>
    public FurionPluginCleanupAbandonedEvent(string pluginId, int attempts) : base(pluginId)
    {
        Attempts = attempts;
        ErrorCode = FurionDefaults.PluginCleanupAbandonedCode;
    }

    /// <inheritdoc />
    public override string? Outcome => "abandoned";

    /// <summary>
    /// 累计尝试次数
    /// </summary>
    public int Attempts { get; init; }
}
