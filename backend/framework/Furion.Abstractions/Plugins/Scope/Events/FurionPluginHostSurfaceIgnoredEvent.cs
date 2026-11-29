// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope.Events;

/// <summary>
/// 插件登记宿主面服务不会生效的事件
/// </summary>
/// <remarks>
/// 插件把宿主面服务或独占选项配置登记进自有容器时发布。
/// 这些登记只在宿主根容器生效，事件只报告不改变登记结果。
/// 清单有上限，未列出的条数见 <see cref="UnlistedCount"/>。
/// </remarks>
/// <param name="PluginId">归属插件标识</param>
/// <param name="ServiceTypeNames">不会生效的服务类型短名，按登记顺序去重且有上限</param>
/// <param name="TotalCount">命中的登记条数，可能大于清单长度</param>
public sealed record FurionPluginHostSurfaceIgnoredEvent(string PluginId, IReadOnlyList<string> ServiceTypeNames, int TotalCount) : IFurionHostOnlyEvent
{
    /// <summary>
    /// 未列出的登记条数
    /// </summary>
    /// <remarks>
    /// 清单截断或同一类型重复登记时大于零。
    /// </remarks>
    public int UnlistedCount => Math.Max(0, TotalCount - ServiceTypeNames.Count);
}
