// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 应用菜单的一个分组
/// </summary>
/// <remarks>
/// 分组里的插件按给定顺序显示在左侧菜单。
/// 分组下没有插件时保存端会丢弃这个分组。
/// </remarks>
/// <param name="Name">分组名</param>
/// <param name="PluginIds">分组内的插件标识，按显示顺序</param>
public sealed record FurionSandboxAppMenuGroup(string Name, IReadOnlyList<string> PluginIds);

/// <summary>
/// 应用工作区的设置
/// </summary>
/// <remarks>
/// 置顶、分组、别名与排序只影响控制台呈现，不改变插件运行状态。
/// </remarks>
/// <param name="PinnedPluginIds">置顶的插件标识，按显示顺序</param>
/// <param name="Groups">菜单分组，按显示顺序</param>
/// <param name="UngroupedPluginIds">未归组插件的显示顺序，缺省的插件排在末尾</param>
/// <param name="Aliases">菜单项别名，键是插件标识，值为别名</param>
public sealed record FurionSandboxAppSettings(
    IReadOnlyList<string> PinnedPluginIds,
    IReadOnlyList<FurionSandboxAppMenuGroup> Groups,
    IReadOnlyList<string> UngroupedPluginIds,
    IReadOnlyDictionary<string, string> Aliases);

/// <summary>
/// 应用设置写入请求
/// </summary>
/// <param name="PinnedPluginIds">置顶的插件标识</param>
/// <param name="Groups">菜单分组</param>
/// <param name="UngroupedPluginIds">未归组插件的显示顺序</param>
/// <param name="Aliases">菜单项别名</param>
public sealed record FurionSandboxAppSettingsWriteRequest(
    IReadOnlyList<string>? PinnedPluginIds,
    IReadOnlyList<FurionSandboxAppMenuGroup>? Groups,
    IReadOnlyList<string>? UngroupedPluginIds,
    IReadOnlyDictionary<string, string>? Aliases);
