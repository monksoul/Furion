// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Plugins.Registry;

/// <summary>
/// 进程型插件运行信息查询面的宿主实现
/// </summary>
/// <remarks>
/// 未装配外部进程宿主时返回空。
/// </remarks>
/// <param name="processHost">外部进程宿主，默认空</param>
internal sealed class FurionPluginProcessObservation(FurionExternalProcessHost? processHost = null) : IFurionPluginProcessObservation
{
    /// <inheritdoc />
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginProcessRuntime? GetProcessRuntime(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return processHost?.GetProcessRuntime(pluginId);
    }
}
