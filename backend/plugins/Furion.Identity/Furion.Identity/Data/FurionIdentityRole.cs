// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 角色实体，对应 Roles 表的一行
/// </summary>
/// <remarks>
/// 角色名全系统唯一。
/// 用户按租户归属角色。
/// </remarks>
public sealed class FurionIdentityRole
{
    /// <summary>
    /// 主键
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 角色名，默认空
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 描述
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// 创建时间，协调世界时 UTC，新增时写入
    /// </summary>
    public DateTime CreatedAt { get; set; }
}
