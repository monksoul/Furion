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
        var scope = tenantId ?? string.Empty;
        await EnsureLastAdministratorRemainsAsync(db, userId, scope, roleIds, cancellationToken).ConfigureAwait(false);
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
        var revokedAt = timeProvider.GetUtcNow();
        await FurionIdentityTokenRevocation.RevokeWithinTransactionAsync(db, [userId], revokedAt, cancellationToken).ConfigureAwait(false);
        if (ownsTransaction)
        {
            await transaction!.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        await RecordRevocationAuditAsync(db, userId, revokedAt, audit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 记录角色变更引起的令牌吊销审计
    /// </summary>
    /// <remarks>
    /// 审计写入失败只忽略，不影响已提交的角色与令牌变更。
    /// </remarks>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="userId">用户标识</param>
    /// <param name="revokedAt">吊销时刻</param>
    /// <param name="audit">登录审计存储，为空时不写审计记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task RecordRevocationAuditAsync(
        FurionIdentityDbContext db,
        int userId,
        DateTimeOffset revokedAt,
        IFurionAuthAuditStore? audit,
        CancellationToken cancellationToken)
    {
        if (audit is null)
        {
            return;
        }

        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new { candidate.Id, candidate.Username })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (user is null)
        {
            return;
        }

        try
        {
            await audit.RecordAsync(
                new FurionAuthAuditEntry(revokedAt, FurionIdentityProviders.Local, user.Username, user.Id, null, FurionAuthAuditOutcome.Revoked, null),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _ = exception;
        }
    }

    /// <summary>
    /// 确保移除管理员角色后仍有可用的管理员
    /// </summary>
    /// <remarks>
    /// 只检查全局段，替换租户段角色不会删除全局管理员分配。
    /// 只检查当前用户是否本来持有内置管理员角色且新角色清单不再包含它。
    /// </remarks>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="userId">用户标识</param>
    /// <param name="scope">本次替换的角色租户段</param>
    /// <param name="roleIds">新的角色标识清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">移除后没有其他启用管理员时抛出</exception>
    private static async Task EnsureLastAdministratorRemainsAsync(FurionIdentityDbContext db, int userId, string scope, IReadOnlyList<int> roleIds, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(scope))
        {
            return;
        }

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
            .AnyAsync(link => link.UserId == userId && link.RoleId == administratorRole && link.TenantId == string.Empty, cancellationToken)
            .ConfigureAwait(false);
        if (!currentlyAdministrator)
        {
            return;
        }

        var otherAdministratorExists = await db.UserRoles.AsNoTracking()
            .Where(link => link.RoleId == administratorRole && link.UserId != userId && link.TenantId == string.Empty)
            .Join(db.Users.Where(user => user.IsEnabled), link => link.UserId, user => user.Id, (_, _) => true)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!otherAdministratorExists)
        {
            throw FurionIdentityException.LastAdminGuard();
        }
    }
}
