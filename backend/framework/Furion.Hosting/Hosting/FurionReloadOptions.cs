// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 插件重载选项
/// </summary>
/// <remarks>
/// 控制是否放行系统级插件。
/// </remarks>
public sealed record FurionReloadOptions
{
    /// <summary>
    /// 是否允许重载系统级插件，默认假
    /// </summary>
    /// <remarks>
    /// 系统级插件必须显式置真，否则重载被拒绝。
    /// </remarks>
    public bool AllowSystem { get; init; }
}
