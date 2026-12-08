// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Data;

/// <summary>
/// 身份域用户角色写入
/// </summary>
/// <remarks>
/// 调用方必须校验角色与租户。
/// </remarks>
internal static class FurionIdentityUserRoleWriter
{
    /// <summary>
    /// 替换用户在指定租户下的角色并吊销其令牌
    /// </summary>
    /// <remarks>
    /// 角色替换与令牌吊销在同一个事务里，任一步失败都回滚。
    /// </remarks>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示全局分配</param>
    /// <param name="roleIds">角色标识清单</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="audit">登录审计存储，为空时不写审计记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task ReplaceAsync(
        FurionIdentityDbContext db,
        int userId,
        string? tenantId,
        IReadOnlyList<int> roleIds,
        TimeProvider timeProvider,
        IFurionAuthAuditStore? audit,
        CancellationToken cancellationToken)
    {
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        await EnsureLastAdministratorRemainsAsync(db, userId, roleIds, cancellationToken).ConfigureAwait(false);
        var scope = tenantId ?? string.Empty;
        var existing = await db.UserRoles
            .Where(link => link.UserId == userId && link.TenantId == scope)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        db.UserRoles.RemoveRange(existing);
        foreach (var roleId in roleIds.Distinct())
        {
            db.UserRoles.Add(new FurionIdentityUserRole { UserId = userId, RoleId = roleId, TenantId = scope });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await FurionIdentityTokenRevocation.RevokeAsync(db, [userId], timeProvider, audit, null, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (ownsTransaction)
        {
            await transaction!.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 确保移除管理员角色后仍有可用的管理员
    /// </summary>
    /// <remarks>
    /// 只检查当前用户是否本来持有内置管理员角色且新角色清单不再包含它。
    /// </remarks>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="userId">用户标识</param>
    /// <param name="roleIds">新的角色标识清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">移除后没有其他启用管理员时抛出</exception>
    private static async Task EnsureLastAdministratorRemainsAsync(FurionIdentityDbContext db, int userId, IReadOnlyList<int> roleIds, CancellationToken cancellationToken)
    {
        var administratorRoleId = await db.Roles.AsNoTracking()
            .Where(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName)
            .Select(role => (int?)role.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (administratorRoleId is not { } administratorRole || roleIds.Contains(administratorRole))
        {
            return;
        }

        var currentlyAdministrator = await db.UserRoles.AsNoTracking()
            .AnyAsync(link => link.UserId == userId && link.RoleId == administratorRole, cancellationToken)
            .ConfigureAwait(false);
        if (!currentlyAdministrator)
        {
            return;
        }

        var otherAdministratorExists = await db.UserRoles.AsNoTracking()
            .Where(link => link.RoleId == administratorRole && link.UserId != userId)
            .Join(db.Users.Where(user => user.IsEnabled), link => link.UserId, user => user.Id, (_, _) => true)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!otherAdministratorExists)
        {
            throw FurionIdentityException.LastAdminGuard();
        }
    }
}
