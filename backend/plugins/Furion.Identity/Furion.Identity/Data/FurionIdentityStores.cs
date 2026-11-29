// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Furion.Identity.Data;

/// <summary>
/// 默认档外部身份绑定存储
/// </summary>
/// <remarks>
/// 绑定按租户隔离。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
internal sealed class EntityFrameworkExternalLoginStore(FurionIdentityDbContext db) : IFurionExternalLoginStore
{
    /// <inheritdoc />
    public async Task<int?> FindUserAsync(string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = tenantId ?? string.Empty;
        return await db.UserLogins.Where(login => login.ProviderId == providerId && login.ExternalKey == externalKey && login.TenantId == tenant).Select(login => (int?)login.UserId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">目标用户不存在时抛出</exception>
    /// <exception cref="FurionIdentityException">目标用户不属于指定租户时抛出</exception>
    public async Task LinkAsync(int userId, string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new { candidate.TenantId })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            throw new ArgumentException("The user does not exist.", nameof(userId));
        }

        if (user.TenantId is not null && !string.Equals(user.TenantId, tenantId, StringComparison.Ordinal))
        {
            throw FurionIdentityException.TenantForbidden();
        }

        db.UserLogins.Add(new FurionIdentityUserLogin { UserId = userId, ProviderId = providerId, ExternalKey = externalKey, TenantId = tenantId ?? string.Empty });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UnlinkAsync(int userId, string providerId, string? tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = tenantId ?? string.Empty;
        var links = await db.UserLogins
            .Where(login => login.ProviderId == providerId && login.UserId == userId && login.TenantId == tenant)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        db.UserLogins.RemoveRange(links);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 默认档角色与权限存储
/// </summary>
/// <remarks>
/// 按租户整组替换用户角色。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
/// <param name="audit">登录审计存储，默认空时不写审计记录</param>
internal sealed class EntityFrameworkRoleStore(FurionIdentityDbContext db, TimeProvider? timeProvider = null, IFurionAuthAuditStore? audit = null) : IFurionRoleStore
{
    /// <summary>
    /// 角色名解析用的角色存储
    /// </summary>
    private readonly IRoleStore<FurionIdentityRole> _roles = new FurionIdentityRoleStore(db);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetRolesAsync(int userId, string tenantId, CancellationToken cancellationToken = default)
    {
        await EnsureUserTenantAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        return await (from link in db.UserRoles.AsNoTracking()
                      join role in db.Roles.AsNoTracking() on link.RoleId equals role.Id
                      where link.UserId == userId && (link.TenantId == string.Empty || link.TenantId == (tenantId ?? string.Empty))
                      select role.Name).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetPermissionsAsync(int userId, string tenantId, CancellationToken cancellationToken = default)
    {
        await EnsureUserTenantAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        var roleIds = await db.UserRoles.AsNoTracking().Where(link => link.UserId == userId && (link.TenantId == string.Empty || link.TenantId == (tenantId ?? string.Empty))).Select(link => link.RoleId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return await db.RolePermissions.AsNoTracking().Where(entry => roleIds.Contains(entry.RoleId)).Select(entry => entry.Permission).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetPermissionsForRoleIdsAsync(IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default)
    {
        if (roleIds.Count == 0)
        {
            return [];
        }

        return await db.RolePermissions.AsNoTracking()
            .Where(link => roleIds.Contains(link.RoleId))
            .Select(link => link.Permission)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">角色名清单为空时抛出</exception>
    public async Task AssignRolesAsync(int userId, string tenantId, IReadOnlyList<string> roles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roles);
        await EnsureUserTenantAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        var requested = roles.Where(static role => !string.IsNullOrWhiteSpace(role)).Distinct(StringComparer.Ordinal).ToArray();
        var roleIds = new List<int>(requested.Length);
        foreach (var name in requested)
        {
            var role = await _roles.FindByNameAsync(name.ToUpperInvariant(), cancellationToken).ConfigureAwait(false);
            if (role is null)
            {
                throw FurionIdentityException.UserRolesInvalid();
            }

            if (!roleIds.Contains(role.Id))
            {
                roleIds.Add(role.Id);
            }
        }

        if (!string.IsNullOrEmpty(tenantId) && requested.Any(role => string.Equals(role, FurionIdentityBootstrapper.BuiltInAdminRoleName, StringComparison.OrdinalIgnoreCase)))
        {
            throw FurionIdentityException.RoleHostDomainRequired();
        }

        await FurionIdentityUserRoleWriter.ReplaceAsync(db, userId, tenantId, roleIds, timeProvider ?? TimeProvider.System, audit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 校验目标用户属于请求租户
    /// </summary>
    /// <param name="userId">目标用户标识</param>
    /// <param name="tenantId">请求租户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentException">目标用户不存在时抛出</exception>
    /// <exception cref="FurionIdentityException">目标用户属于其他租户时抛出</exception>
    private async Task EnsureUserTenantAsync(int userId, string tenantId, CancellationToken cancellationToken)
    {
        var target = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new { user.TenantId })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            throw new ArgumentException("The user does not exist.", nameof(userId));
        }

        if (target.TenantId is not null && !string.Equals(target.TenantId, tenantId, StringComparison.Ordinal))
        {
            throw FurionIdentityException.TenantForbidden();
        }
    }
}

/// <summary>
/// 默认档登录审计存储
/// </summary>
/// <remarks>
/// 返回最近记录，按时间倒序。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
internal sealed class EntityFrameworkAuthAuditStore(FurionIdentityDbContext db) : IFurionAuthAuditStore
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">审计条目为空时抛出</exception>
    public async Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        db.AuthAudits.Add(new FurionIdentityAuthAudit
        {
            TimestampUtc = entry.TimestampUtc.UtcDateTime,
            ProviderId = entry.ProviderId,
            Username = entry.Username,
            UserId = entry.UserId,
            TenantId = entry.TenantId,
            Outcome = entry.Outcome,
            ClientAddress = entry.ClientAddress,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken) =>
        GetRecentAsync(take, tenantId: null, cancellationToken: cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, string? tenantId, CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return [];
        }

        var query = db.AuthAudits.AsNoTracking();
        if (!string.IsNullOrEmpty(tenantId))
        {
            query = query.Where(entry => entry.TenantId == tenantId);
        }

        var rows = await query
            .OrderByDescending(entry => entry.TimestampUtc)
            .ThenByDescending(entry => entry.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows
            .Select(entry => new FurionAuthAuditEntry(
                new DateTimeOffset(DateTime.SpecifyKind(entry.TimestampUtc, DateTimeKind.Utc)),
                entry.ProviderId,
                entry.Username,
                entry.UserId,
                entry.TenantId,
                entry.Outcome,
                entry.ClientAddress))
            .ToArray();
    }
}

/// <summary>
/// 默认档租户成员关系存储
/// </summary>
/// <remarks>
/// 用户所属租户与角色授权租户都算成员关系。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
internal sealed class EntityFrameworkTenantMembershipStore(FurionIdentityDbContext db) : IFurionTenantMembershipStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetTenantsAsync(int userId, CancellationToken cancellationToken = default)
    {
        var owned = await db.Users.AsNoTracking().Where(user => user.Id == userId && user.TenantId != null).Select(user => user.TenantId!).ToListAsync(cancellationToken).ConfigureAwait(false);
        var granted = await db.UserRoles.AsNoTracking().Where(link => link.UserId == userId && link.TenantId != string.Empty).Select(link => link.TenantId!).ToListAsync(cancellationToken).ConfigureAwait(false);
        return owned.Concat(granted).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc />
    public async Task<bool> IsMemberAsync(int userId, string tenantId, CancellationToken cancellationToken = default)
        => await db.Users.AnyAsync(user => user.Id == userId && user.TenantId == tenantId, cancellationToken).ConfigureAwait(false)
            || await db.UserRoles.AnyAsync(link => link.UserId == userId && link.TenantId == (tenantId ?? string.Empty), cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// 用户写入的保存入口，并发冲突抛身份域异常
/// </summary>
/// <remarks>
/// 并发改同一用户时只有一个成功，另一个按 409 报冲突。
/// </remarks>
internal static class FurionIdentitySave
{
    /// <summary>
    /// 保存改动，并发冲突转身份域异常
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionIdentityException">写入与别的操作冲突时抛出</exception>
    public static async Task SaveAsync(FurionIdentityDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw FurionIdentityException.ConcurrentUpdate();
        }
    }
}
