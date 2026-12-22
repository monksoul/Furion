// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 进程磁盘 IO 读数面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用。
/// 平台不提供读数或进程已退出时返回假。
/// </remarks>
public interface IFurionProcessIoObservation
{
    /// <summary>
    /// 读取指定进程的累计磁盘 IO
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <param name="reading">累计读数，读取失败时为零</param>
    /// <returns>读取成功返回真</returns>
    bool TryRead(int processId, out FurionProcessIoReading reading);

    /// <summary>
    /// 读取当前进程的累计磁盘 IO
    /// </summary>
    /// <param name="reading">累计读数，读取失败时为零</param>
    /// <returns>读取成功返回真</returns>
    bool TryReadCurrentProcess(out FurionProcessIoReading reading);
}
