// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件已停用事件
/// </summary>
/// <remarks>
/// 插件停止运行、不再接受请求后发布。
/// 宿主关闭、禁用、卸载、重载与升级都会发布。
/// </remarks>
/// <param name="pluginId">插件标识</param>
public sealed class FurionPluginDeactivatedEvent(string pluginId) : FurionPluginEvent(pluginId)
{
    /// <inheritdoc />
    public override string? Outcome => "succeeded";

    /// <inheritdoc />
    public override string? Stage => "deactivate";
}
