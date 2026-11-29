// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// 管理面 CLI 共用的默认值
/// </summary>
internal static class FurionManagementDefaults
{
    /// <summary>
    /// 帮助文本里的管理面基址示例
    /// </summary>
    internal const string ExampleBaseUrl = "http://127.0.0.1:<port>/furion";

    /// <summary>
    /// 受管重启端点路径
    /// </summary>
    internal const string HostRestartPath = "/host/restart";
}
