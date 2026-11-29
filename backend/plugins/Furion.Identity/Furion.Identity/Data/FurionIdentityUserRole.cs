// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 用户角色关联实体
/// </summary>
/// <remarks>
/// 用户标识、角色标识与租户标识组成联合主键。
/// </remarks>
internal sealed class FurionIdentityUserRole
{
    /// <summary>
    /// 用户主键
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// 角色主键
    /// </summary>
    public int RoleId { get; set; }

    /// <summary>
    /// 归属租户标识，默认空表示全局分配
    /// </summary>
    public string TenantId { get; set; } = string.Empty;
}
