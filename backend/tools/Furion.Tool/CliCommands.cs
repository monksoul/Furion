// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// 命令行子命令清单
/// </summary>
/// <remarks>
/// 子命令名称与说明，顶层用法与最近命令建议都读取这里。
/// </remarks>
internal static class CliCommands
{
    /// <summary>
    /// 全部子命令与一句话说明
    /// </summary>
    public static readonly IReadOnlyList<(string Name, string Description)> All =
    [
        ("pack", "Stage a plugin staging directory into a .fpkg package."),
        ("schema", "Export the plugin manifest JSON schema."),
        ("new", "Scaffold a new Furion plugin project from the furion-plugin template."),
        ("diagnose", "Diagnose plugin unload residue on a running host."),
        ("restart", "Request a managed host restart to release unreclaimed plugin load contexts."),
        ("bootstrap", "Download official plugins into the host bundled directory for offline first start."),
        ("install", "Install a .fpkg package or a plugin from a feed."),
        ("upgrade", "Upgrade an installed plugin from a .fpkg package or a feed."),
        ("uninstall", "Uninstall a plugin from a running host."),
        ("enable", "Enable an installed plugin in a running host."),
        ("disable", "Disable an installed plugin in a running host."),
        ("reload", "Reload an enabled plugin in a running host.")
    ];

    /// <summary>
    /// 全部子命令名称
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = [.. All.Select(command => command.Name)];
}
