// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 一条缓存驱逐规则
/// </summary>
/// <remarks>
/// 运行时版本不在区间内时停用。
/// 任一必需目标类型取不到时停用。
/// </remarks>
/// <param name="Name">规则名，配置里按名字关闭单条规则</param>
/// <param name="AnchorType">这条规则对应的锚点实现类型</param>
/// <param name="Targets">规则依赖的必需目标类型全名</param>
/// <param name="MinimumVersion">规则适用的运行时版本下限，包含下限版本</param>
/// <param name="MaximumVersion">规则适用的运行时版本上限，不包含上限版本</param>
internal sealed record FurionCacheEvictionRule(
    string Name,
    Type AnchorType,
    IReadOnlyList<string> Targets,
    Version MinimumVersion,
    Version MaximumVersion);
