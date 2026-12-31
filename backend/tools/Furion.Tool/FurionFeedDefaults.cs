// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// 插件源与引导命令的默认值
/// </summary>
internal static class FurionFeedDefaults
{
    /// <summary>
    /// 官方插件源的索引地址
    /// </summary>
    internal const string OfficialFeedLocation = "https://fpkg.net/feed/index.json";

    /// <summary>
    /// 默认随宿主分发目录名
    /// </summary>
    internal const string BundledDirectoryName = "furion-bundled";

    /// <summary>
    /// 首次启动默认引导的官方插件标识
    /// </summary>
    internal static readonly string[] OfficialPluginIds = ["furion-identity", "furion-sandbox"];
}
