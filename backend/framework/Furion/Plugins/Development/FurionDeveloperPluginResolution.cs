// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件解析结果
/// </summary>
/// <remarks>
/// 目录清单是最终要装载的插件目录，已按依赖顺序排好。
/// 来源取命中的最高优先级。
/// 没有开发模式来源时来源为生产路径，两个清单都为空。
/// </remarks>
/// <param name="Source">总体来源优先级</param>
/// <param name="Directories">有效插件目录清单</param>
/// <param name="Plugins">有效插件条目清单</param>
internal sealed record FurionDeveloperPluginResolution(
    FurionDeveloperPluginSource Source,
    IReadOnlyList<string> Directories,
    IReadOnlyList<FurionDeveloperPluginEntry> Plugins);
