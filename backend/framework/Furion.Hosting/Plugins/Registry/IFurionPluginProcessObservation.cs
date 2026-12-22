// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 进程型插件运行信息查询面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用。
/// 插件不是进程型或进程未运行时返回空。
/// </remarks>
public interface IFurionPluginProcessObservation
{
    /// <summary>
    /// 读取进程型插件的运行信息
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>进程运行信息，进程未运行时为空</returns>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    FurionPluginProcessRuntime? GetProcessRuntime(string pluginId);
}
