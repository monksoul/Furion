// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 卸载插件的执行计划
/// </summary>
/// <remarks>
/// 只给出能否卸载与卸载顺序，不执行卸载。
/// 有依赖者时只能级联卸载，否则拒绝生成计划。
/// </remarks>
internal sealed record FurionUninstallPlan
{
    /// <summary>
    /// 待卸载插件的依赖者标识，不级联时阻止卸载
    /// </summary>
    public required IReadOnlyList<string> BlockedBy { get; init; }

    /// <summary>
    /// 卸载顺序
    /// </summary>
    /// <remarks>
    /// 依赖者在前，被依赖插件在最后。
    /// </remarks>
    public required IReadOnlyList<string> Order { get; init; }
}
