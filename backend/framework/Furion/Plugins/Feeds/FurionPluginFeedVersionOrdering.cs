// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包版本排序
/// </summary>
/// <remarks>
/// 按语义化版本从高到低排列。
/// 语义版本相同时按文本序数降序排列。
/// </remarks>
internal static class FurionPluginFeedVersionOrdering
{
    /// <summary>
    /// 按版本从高到低排列
    /// </summary>
    /// <param name="versions">版本清单</param>
    /// <returns>排序后的版本数组</returns>
    internal static FurionPluginFeedVersion[] OrderDescending(IEnumerable<FurionPluginFeedVersion> versions) =>
        [.. versions
            .Select(static version => (Version: version, Parsed: FurionSemanticVersion.Parse(version.Version)))
            .OrderByDescending(static pair => pair.Parsed)
            .ThenByDescending(static pair => pair.Version.Version, StringComparer.Ordinal)
            .Select(static pair => pair.Version)];
}
