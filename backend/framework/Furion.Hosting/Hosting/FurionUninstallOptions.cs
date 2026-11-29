// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 插件卸载选项
/// </summary>
public sealed record FurionUninstallOptions
{
    /// <summary>
    /// 是否级联卸载反向依赖者，默认假
    /// </summary>
    /// <remarks>
    /// 为假且存在反向依赖者时卸载被拒绝。
    /// 反向依赖者就是依赖了被卸载插件的其他插件。
    /// </remarks>
    public bool Cascade { get; init; }

    /// <summary>
    /// 卸载时是否删除插件数据目录，默认假
    /// </summary>
    public bool RemoveData { get; init; }

    /// <summary>
    /// 是否允许卸载系统级插件，默认假
    /// </summary>
    /// <remarks>
    /// 系统级插件必须显式置真，否则卸载被拒绝。
    /// </remarks>
    public bool AllowSystem { get; init; }
}
