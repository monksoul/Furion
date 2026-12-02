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
    /// 按租户范围过滤用户
    /// </summary>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <returns>用户查询</returns>
    private IQueryable<FurionIdentityUser> Scoped(string? tenantId)
        => string.IsNullOrEmpty(tenantId) ? db.Users.AsQueryable() : db.Users.Where(user => user.TenantId == tenantId);
}
