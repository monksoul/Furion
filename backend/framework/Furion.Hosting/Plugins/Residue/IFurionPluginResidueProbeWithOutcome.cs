// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.Loader;

namespace Furion.Plugins.Residue;

/// <summary>
/// 能够报告结构化自检结局的残留探针
/// </summary>
/// <remarks>
/// 实现方同时实现 <see cref="IFurionPluginResidueProbe" />。
/// 需要区分干净、残留与未知时调用 <see cref="InspectOutcome" />。
/// 两个检查方法都必须快速返回且不抛异常。
/// </remarks>
public interface IFurionPluginResidueProbeWithOutcome : IFurionPluginResidueProbe
{
    /// <summary>
    /// 返回结构化自检结局
    /// </summary>
    /// <param name="pluginId">被卸载插件标识</param>
    /// <param name="unloadedContext">已卸载装载上下文弱引用，为空或目标已回收时返回干净结局</param>
    /// <returns>结构化自检结局</returns>
    FurionPluginResidueProbeOutcome InspectOutcome(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext);
}
