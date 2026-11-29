// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 用户角色关联行，记录用户与角色的一条关联
/// </summary>
/// <remarks>
/// 只读数据，属性只能在创建对象时赋值。
/// </remarks>
public sealed class FurionUserRoleRow
{
    /// <summary>
    /// 构造用户角色关联行
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="roleId">角色标识</param>
    /// <param name="roleName">角色名</param>
    public FurionUserRoleRow(int userId, int roleId, string roleName)
    {
        UserId = userId;
        RoleId = roleId;
        RoleName = roleName;
    }

    /// <summary>
    /// 用户标识
    /// </summary>
    public int UserId { get; init; }

    /// <summary>
    /// 角色标识
    /// </summary>
    public int RoleId { get; init; }

    /// <summary>
    /// 角色名
    /// </summary>
    public string RoleName { get; init; }
}
