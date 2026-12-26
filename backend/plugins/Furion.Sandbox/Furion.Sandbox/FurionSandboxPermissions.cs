// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Sandbox;

/// <summary>
/// 管理控制台使用的权限短码
/// </summary>
/// <remarks>
/// 大脑给短码加上管理控制台插件标识，拼成完整权限码。
/// </remarks>
internal static class FurionSandboxPermissions
{
    /// <summary>
    /// 管理插件的总权限
    /// </summary>
    /// <remarks>
    /// 本类其余以 <c>plugins</c> 开头的权限码都是下级权限。
    /// </remarks>
    public const string ManagePlugins = "plugins.manage";

    /// <summary>
    /// 查看插件
    /// </summary>
    public const string ViewPlugins = "plugins.view";

    /// <summary>
    /// 安装插件
    /// </summary>
    public const string InstallPlugins = "plugins.install";

    /// <summary>
    /// 管理受信作者
    /// </summary>
    public const string TrustAuthors = "plugins.trust";

    /// <summary>
    /// 升级插件
    /// </summary>
    public const string UpgradePlugins = "plugins.upgrade";

    /// <summary>
    /// 启用插件
    /// </summary>
    public const string EnablePlugins = "plugins.enable";

    /// <summary>
    /// 禁用插件
    /// </summary>
    public const string DisablePlugins = "plugins.disable";

    /// <summary>
    /// 重载插件
    /// </summary>
    public const string ReloadPlugins = "plugins.reload";

    /// <summary>
    /// 卸载插件
    /// </summary>
    public const string UninstallPlugins = "plugins.uninstall";

    /// <summary>
    /// 查看健康
    /// </summary>
    public const string ViewHealth = "health.view";

    /// <summary>
    /// 查看宿主系统信息
    /// </summary>
    public const string ViewHost = "host.view";

    /// <summary>
    /// 重启宿主
    /// </summary>
    public const string RestartHost = "host.restart";

    /// <summary>
    /// 强制回收宿主托管内存
    /// </summary>
    public const string CollectGarbage = "host.collect-garbage";

    /// <summary>
    /// 查看可观测数据
    /// </summary>
    public const string ViewObservability = "observability.view";

    /// <summary>
    /// 查看设置
    /// </summary>
    public const string ViewSettings = "settings.view";

    /// <summary>
    /// 管理设置
    /// </summary>
    public const string ManageSettings = "settings.manage";

    /// <summary>
    /// 查看访问管理面
    /// </summary>
    public const string ViewAccess = "access.view";

    /// <summary>
    /// 查看管理审计
    /// </summary>
    public const string ViewAudits = "audits.view";

    /// <summary>
    /// 管理访问管理面
    /// </summary>
    /// <remarks>
    /// 本类其余以 <c>access</c> 开头的权限码都是下级权限。
    /// </remarks>
    public const string ManageAccess = "access.manage";

    /// <summary>
    /// 总权限的声明承载类型
    /// </summary>
    /// <remarks>
    /// 权限目录由大脑扫描插件程序集里的 <see cref="FurionPermissionAttribute"/> 声明生成。
    /// 本类型必须是非抽象普通类型，且不能是控制器。
    /// </remarks>
    [FurionPermission(ManagePlugins, "Manage plugins", Description = "Grants every plugin-management permission below it.")]
    internal sealed class PermissionDeclaration;

    /// <summary>
    /// 访问管理总权限的声明承载类型
    /// </summary>
    /// <remarks>
    /// 权限目录由大脑扫描插件程序集里的 <see cref="FurionPermissionAttribute"/> 声明生成。
    /// 本类型必须是非抽象普通类型，且不能是控制器。
    /// </remarks>
    [FurionPermission(ManageAccess, "Manage access administration", Description = "Grants every access-administration permission below it.")]
    internal sealed class AccessPermissionDeclaration;
}
