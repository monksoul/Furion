// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件条目
/// </summary>
/// <remarks>
/// 标识、版本和依赖取自这个目录下的 furion-plugin.json。
/// 目录是规范化后的绝对路径。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Version">插件版本</param>
/// <param name="Directory">插件目录</param>
/// <param name="Source">来源优先级</param>
/// <param name="Dependencies">依赖声明</param>
internal sealed record FurionDeveloperPluginEntry(
    string PluginId,
    string Version,
    string Directory,
    FurionDeveloperPluginSource Source,
    IReadOnlyList<FurionPluginDependency> Dependencies);
