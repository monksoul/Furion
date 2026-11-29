// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 角色权限关联实体
/// </summary>
/// <remarks>
/// 角色标识与权限标识组成联合主键。
/// </remarks>
internal sealed class FurionIdentityRolePermission
{
    /// <summary>
    /// 角色主键
    /// </summary>
    public int RoleId { get; set; }

    /// <summary>
    /// 权限标识，最长 128 个字符，默认空
    /// </summary>
    public string Permission { get; set; } = string.Empty;
}
