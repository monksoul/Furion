// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using System.Runtime.Loader;

namespace Furion.Plugins.Residue;

/// <summary>
/// 插件残留探针
/// </summary>
/// <remarks>
/// 宿主侧子系统实现本接口，在卸载诊断时自检是否还持有插件引用。
/// 只供宿主侧实现，不得引用会被卸载的插件程序集或类型，自检要快速返回且不抛异常。
/// 要释放自己创建的资源请用 <see cref="IFurionPluginResourceLedger"/>，不要用本探针。
/// </remarks>
public interface IFurionPluginResidueProbe
{
    /// <summary>
    /// 持有源稳定标识
    /// </summary>
    /// <remarks>
    /// 取 <see cref="FurionPluginResidueSources"/> 的常量或自定义的唯一名。
    /// </remarks>
    string Source { get; }

    /// <summary>
    /// 自检是否仍持有指定插件的引用
    /// </summary>
    /// <remarks>
    /// 已卸载装载上下文为空时按插件标识全量统计。
    /// 已卸载装载上下文不为空时只统计归属这个上下文的制品，重载或升级后新副本的注册不计为残留。
    /// 入参是弱引用，自检不得把取到的强引用存起来。
    /// </remarks>
    /// <param name="pluginId">被卸载插件标识</param>
    /// <param name="unloadedContext">已卸载装载上下文弱引用，为空表示不区分新旧副本</param>
    /// <returns>有残留返回残留条目，已全部释放时为空</returns>
    FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext);
}
