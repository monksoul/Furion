// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel;

namespace Furion.Identity.Security;

/// <summary>
/// 角色管理面只读查询
/// </summary>
/// <remarks>
/// 内部实现类型，不属于插件契约公开面。
/// 列表按角色标识顺序返回。
/// 角色实体由原生角色管理器写入，本类只读。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class FurionIdentityRoleReader(FurionIdentityDbContext db)
{
    /// <summary>
    /// 分页读取角色
    /// </summary>
    /// <param name="page">页码，从 1 开始</param>
    /// <param name="pageSize">每页行数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>当前页角色与总行数</returns>
    public async Task<(IReadOnlyList<FurionRoleDirectoryRow> Items, int Total)> ListAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = db.Roles.AsNoTracking().OrderBy(role => role.Id);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var rows = await query.Skip(skip).Take(pageSize)
            .Select(role => new
            {
                role.Id,
                role.Name,
                role.Description,
                UserCount = db.UserRoles.Count(link => link.RoleId == role.Id),
                PermissionCount = db.RolePermissions.Count(link => link.RoleId == role.Id),
                role.CreatedAt
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        IReadOnlyList<FurionRoleDirectoryRow> items =
        [
            .. rows.Select(role => new FurionRoleDirectoryRow(
                role.Id,
                role.Name,
                role.Description,
                role.UserCount,
                role.PermissionCount,
                AsUtc(role.CreatedAt)))
        ];
        return (items, total);
    }

    /// <summary>
    /// 读取全部角色
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部角色行</returns>
    public async Task<IReadOnlyList<FurionRoleDirectoryRow>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.Roles.AsNoTracking().OrderBy(role => role.Id)
            .Select(role => new
            {
                role.Id,
                role.Name,
                role.Description,
                UserCount = db.UserRoles.Count(link => link.RoleId == role.Id),
                PermissionCount = db.RolePermissions.Count(link => link.RoleId == role.Id),
                role.CreatedAt
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. rows.Select(role => new FurionRoleDirectoryRow(
                role.Id,
                role.Name,
                role.Description,
                role.UserCount,
                role.PermissionCount,
                AsUtc(role.CreatedAt)))
        ];
    }

    /// <summary>
    /// 按标识查询角色
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到时返回角色目录行，找不到返回空</returns>
    public async Task<FurionRoleDirectoryRow?> FindAsync(int roleId, CancellationToken cancellationToken = default)
    {
        var row = await db.Roles.AsNoTracking()
            .Where(role => role.Id == roleId)
            .Select(role => new
            {
                role.Id,
                role.Name,
                role.Description,
                UserCount = db.UserRoles.Count(link => link.RoleId == role.Id),
                PermissionCount = db.RolePermissions.Count(link => link.RoleId == role.Id),
                role.CreatedAt
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null
            ? null
            : new FurionRoleDirectoryRow(
                row.Id,
                row.Name,
                row.Description,
                row.UserCount,
                row.PermissionCount,
                AsUtc(row.CreatedAt));
    }

    /// <summary>
    /// 把数据库回读的时间标记为 UTC
    /// </summary>
    /// <param name="value">数据库回读的时间</param>
    /// <returns>UTC 时间</returns>
    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>
    /// 读角色成员标识
    /// </summary>
    /// <param name="roleId">角色标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色成员的用户标识清单</returns>
    public async Task<IReadOnlyList<int>> GetMemberIdsAsync(int roleId, CancellationToken cancellationToken = default)
        => await db.UserRoles.AsNoTracking()
            .Where(link => link.RoleId == roleId)
            .Select(link => link.UserId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
