// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;

namespace Furion.Plugins.Registry;

/// <summary>
/// 安装插件的执行计划
/// </summary>
/// <remarks>
/// 只给出缺失依赖与安装顺序，不执行安装。
/// </remarks>
internal sealed record FurionInstallPlan
{
    /// <summary>
    /// 缺失依赖
    /// </summary>
    public required IReadOnlyList<FurionPluginDependency> Missing { get; init; }

    /// <summary>
    /// 待启用的依赖标识
    /// </summary>
    public required IReadOnlyList<string> ToEnable { get; init; }

    /// <summary>
    /// 安装顺序
    /// </summary>
    /// <remarks>
    /// 依赖在前，待安装插件在最后。
    /// </remarks>
    public required IReadOnlyList<string> Order { get; init; }
}
