// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 进程运行信息只读查询面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用。
/// 进程已退出或读数失败时返回空。
/// </remarks>
public interface IFurionProcessRuntimeObservation
{
    /// <summary>
    /// 读取指定进程的运行信息
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <returns>运行信息，进程已退出或读数失败时为空</returns>
    FurionProcessRuntimeSnapshot? Get(int processId);

    /// <summary>
    /// 读取当前进程的运行信息
    /// </summary>
    /// <returns>运行信息，读数失败时为空</returns>
    FurionProcessRuntimeSnapshot? GetCurrentProcess();
}
