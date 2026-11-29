// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 角色目录行，一个角色一条记录
/// </summary>
/// <remarks>
/// 只读数据，属性只能在创建对象时赋值。
/// </remarks>
public sealed class FurionRoleDirectoryRow
{
    /// <summary>
    /// 构造角色目录行
    /// </summary>
    /// <param name="id">角色标识</param>
    /// <param name="name">角色名</param>
    /// <param name="description">描述，没有时为空</param>
    /// <param name="userCount">关联用户数</param>
    /// <param name="permissionCount">关联权限数</param>
    /// <param name="createdAt">创建时间，协调世界时 UTC</param>
    public FurionRoleDirectoryRow(int id, string name, string? description, int userCount, int permissionCount, DateTime createdAt)
    {
        Id = id;
        Name = name;
        Description = description;
        UserCount = userCount;
        PermissionCount = permissionCount;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// 角色标识
    /// </summary>
    public int Id { get; init; }

    /// <summary>
    /// 角色名
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// 描述，没有时为空
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// 关联用户数
    /// </summary>
    public int UserCount { get; init; }

    /// <summary>
    /// 关联权限数
    /// </summary>
    public int PermissionCount { get; init; }

    /// <summary>
    /// 创建时间，协调世界时 UTC
    /// </summary>
    public DateTime CreatedAt { get; init; }
}
