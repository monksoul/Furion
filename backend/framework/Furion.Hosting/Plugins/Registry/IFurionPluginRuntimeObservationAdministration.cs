// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.Residue;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件健康与残留查询面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用。
/// 未装配健康检查执行器时，健康查询返回空。
/// 未装配残留诊断器时，残留查询返回空。
/// </remarks>
public interface IFurionPluginRuntimeObservationAdministration
{
    /// <summary>
    /// 实时评估单个运行插件的健康状态
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>健康报告，插件没有运行时为空</returns>
    Task<FurionPluginHealthReport?> GetHealthAsync(string pluginId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 实时评估全部运行插件的健康状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>健康报告清单</returns>
    Task<IReadOnlyList<FurionPluginHealthReport>> CheckHealthAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 最近卸载留下的残留诊断报告清单
    /// </summary>
    /// <remarks>
    /// 每个被卸载插件保留最近一份报告，宿主重启后清空。
    /// </remarks>
    IReadOnlyList<FurionPluginResidueReport> UnloadResidues { get; }

    /// <summary>
    /// 查询指定插件最近一次卸载残留诊断报告
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>诊断报告，这个插件本进程没有卸载过时为空</returns>
    Task<FurionPluginResidueReport?> GetUnloadResidueAsync(string pluginId, CancellationToken cancellationToken = default);
}
