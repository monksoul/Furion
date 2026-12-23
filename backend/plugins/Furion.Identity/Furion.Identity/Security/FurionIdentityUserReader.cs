// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel;

namespace Furion.Identity.Security;

/// <summary>
/// 用户管理面只读查询
/// </summary>
/// <remarks>
/// 内部实现类型，不属于插件契约公开面。
/// 列表与详情按租户标识过滤，空时查全部用户。
/// 查询不返回口令散列。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class FurionIdentityUserReader(FurionIdentityDbContext db)
{
    /// <summary>
    /// 分页读取用户
    /// </summary>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="page">页码，从 1 开始</param>
    /// <param name="pageSize">每页行数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>当前页用户与总行数</returns>
    public async Task<(IReadOnlyList<FurionUserDirectoryRow> Items, int Total)> ListAsync(string? tenantId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = Scoped(tenantId).AsNoTracking().OrderBy(user => user.Id);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var rows = await query.Skip(skip).Take(pageSize)
            .Select(user => new { user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, user.CreatedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        IReadOnlyList<FurionUserDirectoryRow> items =
        [
            .. rows.Select(user => new FurionUserDirectoryRow(
                user.Id,
                user.Username,
                user.DisplayName,
                user.Email,
                user.IsEnabled,
                AsUtc(user.CreatedAt)))
        ];
        return (items, total);
    }

    /// <summary>
    /// 读取全部用户
    /// </summary>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部用户行</returns>
    public async Task<IReadOnlyList<FurionUserDirectoryRow>> ListAllAsync(string? tenantId, CancellationToken cancellationToken = default)
    {
        var rows = await Scoped(tenantId).AsNoTracking().OrderBy(user => user.Id)
            .Select(user => new { user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, user.CreatedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. rows.Select(user => new FurionUserDirectoryRow(
                user.Id,
                user.Username,
                user.DisplayName,
                user.Email,
                user.IsEnabled,
                AsUtc(user.CreatedAt)))
        ];
    }

    /// <summary>
    /// 按标识查询用户
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>找到时返回用户目录行，找不到返回空</returns>
    public async Task<FurionUserDirectoryRow?> FindAsync(int userId, string? tenantId, CancellationToken cancellationToken = default)
    {
        var row = await Scoped(tenantId).AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new { user.Id, user.Username, user.DisplayName, user.Email, user.IsEnabled, user.CreatedAt })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null
            ? null
            : new FurionUserDirectoryRow(row.Id, row.Username, row.DisplayName, row.Email, row.IsEnabled, AsUtc(row.CreatedAt));
    }

    /// <summary>
    /// 把数据库回读的时间标记为 UTC
    /// </summary>
    /// <param name="value">数据库回读的时间</param>
    /// <returns>UTC 时间</returns>
    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>
    /// 判断用户是否可参与角色分配
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户存在且属于当前租户或为全局用户时返回真</returns>
    public async Task<bool> IsRoleAssignableAsync(int userId, string? tenantId, CancellationToken cancellationToken = default)
    {
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrEmpty(tenantId))
        {
            query = query.Where(user => user.TenantId == tenantId || user.TenantId == null);
        }

        return await query.AnyAsync(user => user.Id == userId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读取受保护的用户标识
    /// </summary>
    /// <remarks>
    /// 宿主域里最后一个启用管理员受保护，不能删除或停用。
    /// 没有管理员角色或没有启用管理员时返回空清单。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>受保护的用户标识清单</returns>
    public async Task<IReadOnlyList<int>> ListProtectedUserIdsAsync(CancellationToken cancellationToken = default)
    {
        var administratorRoleId = await db.Roles.AsNoTracking()
            .Where(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName)
            .Select(role => (int?)role.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (administratorRoleId is not { } administratorRole)
        {
            return [];
        }

        var holders = await db.UserRoles.AsNoTracking()
            .Where(link => link.RoleId == administratorRole && link.TenantId == string.Empty)
            .Select(link => link.UserId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (holders.Count == 0)
        {
            return [];
        }

        var enabled = await db.Users.AsNoTracking()
            .Where(user => user.IsEnabled && holders.Contains(user.Id))
            .Select(user => user.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return enabled.Count == 1 ? enabled : [];
    }

    /// <summary>
    /// 按租户范围过滤用户
    /// </summary>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <returns>用户查询</returns>
    private IQueryable<FurionIdentityUser> Scoped(string? tenantId)
        => string.IsNullOrEmpty(tenantId) ? db.Users.AsQueryable() : db.Users.Where(user => user.TenantId == tenantId);
}
