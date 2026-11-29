// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 身份插件使用的权限短码
/// </summary>
/// <remarks>
/// 大脑给短码加上身份插件标识，拼成完整权限码。
/// </remarks>
internal static class FurionIdentityPermissions
{
    /// <summary>
    /// 查看登录审计
    /// </summary>
    public const string ViewAudits = "audits.view";

    /// <summary>
    /// 查看角色
    /// </summary>
    public const string ViewRoles = "roles.view";

    /// <summary>
    /// 管理角色
    /// </summary>
    public const string ManageRoles = "roles.manage";

    /// <summary>
    /// 查看用户
    /// </summary>
    public const string ViewUsers = "users.view";

    /// <summary>
    /// 管理用户
    /// </summary>
    public const string ManageUsers = "users.manage";
}
