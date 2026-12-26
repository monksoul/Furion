// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主垃圾回收执行面
/// </summary>
public interface IFurionSandboxGarbageCollector
{
    /// <summary>
    /// 强制回收一次托管内存
    /// </summary>
    /// <returns>回收结果，已有回收在进行中时为空</returns>
    FurionSandboxGarbageCollectionRow? Collect();
}
