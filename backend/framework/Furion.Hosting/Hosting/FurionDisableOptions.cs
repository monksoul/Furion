// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 插件禁用选项
/// </summary>
/// <remarks>
/// 控制是否级联禁用依赖者与是否放行系统级插件。
/// </remarks>
public sealed record FurionDisableOptions
{
    /// <summary>
    /// 是否级联禁用依赖本插件的插件，默认假
    /// </summary>
    /// <remarks>
    /// 为假且仍有依赖者时，禁用被拒绝。
    /// </remarks>
    public bool Cascade { get; init; }

    /// <summary>
    /// 是否允许禁用系统级插件，默认假
    /// </summary>
    /// <remarks>
    /// 系统级插件必须显式置真，否则禁用被拒绝。
    /// </remarks>
    public bool AllowSystem { get; init; }
}
