// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Furion.Identity.Security;

/// <summary>
/// 现有用户表的 Identity 用户存储
/// </summary>
/// <remarks>
/// 用户名按规范化列匹配，大小写不敏感。
/// 锁定状态与失败次数存在用户表里，失败限流另按用户名与客户端地址计数。
/// 数据库拒绝保存时返回 Identity 失败结果。
/// </remarks>
internal sealed class FurionIdentityUserStore : IUserStore<FurionIdentityUser>, IUserPasswordStore<FurionIdentityUser>, IUserLockoutStore<FurionIdentityUser>, IUserRoleStore<FurionIdentityUser>
{
    /// <summary>
    /// 身份数据库上下文
    /// </summary>
    private readonly FurionIdentityDbContext _db;

    /// <summary>
    /// 创建用户存储
    /// </summary>
    /// <param name="db">身份数据库上下文</param>
    /// <exception cref="ArgumentNullException">数据库上下文为空时抛出</exception>
    public FurionIdentityUserStore(FurionIdentityDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        _db = db;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<IdentityResult> CreateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureNormalizedUsername(user);
        _db.Users.Add(user);
        return await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 删除用户时一并清理角色关联、刷新令牌与外部身份。
    /// 删除同一租户范围最后一个启用用户时返回失败结果，错误码为 <c>user.last_enabled_guard</c>。
    /// </remarks>
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.IsEnabled && await _db.Users.CountAsync(candidate => candidate.TenantId == user.TenantId && candidate.IsEnabled, cancellationToken).ConfigureAwait(false) <= 1)
        {
            return IdentityResult.Failed(new IdentityError
            {
                Code = "user.last_enabled_guard",
                Description = "At least one enabled user must remain."
            });
        }

        var userRoles = await _db.UserRoles.Where(link => link.UserId == user.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var refreshTokens = await _db.RefreshTokens.Where(token => token.UserId == user.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var userLogins = await _db.UserLogins.Where(login => login.UserId == user.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        _db.UserRoles.RemoveRange(userRoles);
        _db.RefreshTokens.RemoveRange(refreshTokens);
        _db.UserLogins.RemoveRange(userLogins);
        _db.Users.Remove(user);
        return await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public async Task<FurionIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        return await _db.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">用户名为空或只含空白时抛出</exception>
    public async Task<FurionIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedUserName);
        var normalized = normalizedUserName.Trim().ToUpperInvariant();
        return await _db.Users.FirstOrDefaultAsync(user => user.NormalizedUsername == normalized, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<string?> GetNormalizedUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult<string?>(user.NormalizedUsername);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 空串表示没有口令，这里返回空，移除口令后可以再次设置。
    /// </remarks>
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<string?> GetPasswordHashAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(string.IsNullOrEmpty(user.PasswordHash) ? null : user.PasswordHash);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<string> GetUserIdAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(user.Id.ToString(CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<string?> GetUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult<string?>(user.Username);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<bool> HasPasswordAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<int> GetAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(user.AccessFailedCount);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<bool> GetLockoutEnabledAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task<DateTimeOffset?> GetLockoutEndDateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(user.LockoutEnd);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<int> IncrementAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var userId = user.Id;
        await _db.Users
            .Where(candidate => candidate.Id == userId)
            .ExecuteUpdateAsync(setter => setter.SetProperty(candidate => candidate.AccessFailedCount, candidate => candidate.AccessFailedCount + 1), cancellationToken)
            .ConfigureAwait(false);
        var count = await _db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => candidate.AccessFailedCount)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        user.AccessFailedCount = count;
        return count;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task ResetAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.AccessFailedCount = 0;
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task SetLockoutEnabledAsync(FurionIdentityUser user, bool enabled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task SetLockoutEndDateAsync(FurionIdentityUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.LockoutEnd = lockoutEnd;
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task SetNormalizedUserNameAsync(FurionIdentityUser user, string? normalizedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.NormalizedUsername = normalizedName ?? string.Empty;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task SetPasswordHashAsync(FurionIdentityUser user, string? passwordHash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.PasswordHash = passwordHash ?? string.Empty;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public Task SetUserNameAsync(FurionIdentityUser user, string? userName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.Username = userName ?? string.Empty;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 停用同一租户范围最后一个启用用户时返回失败结果。
    /// 错误码为 <c>user.last_enabled_guard</c>。
    /// </remarks>
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureNormalizedUsername(user);
        var entry = _db.Entry(user);
        var originallyEnabled = entry.OriginalValues[nameof(FurionIdentityUser.IsEnabled)] is bool value ? value : user.IsEnabled;
        if (originallyEnabled && !user.IsEnabled)
        {
            var targetTenantScope = _db.Users.Where(candidate => candidate.TenantId == user.TenantId);
            var disabled = await FurionIdentityUserDisabling.Guarded(targetTenantScope, user.Id)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(candidate => candidate.IsEnabled, false)
                        .SetProperty(candidate => candidate.DisplayName, user.DisplayName)
                        .SetProperty(candidate => candidate.Email, user.Email),
                    cancellationToken)
                .ConfigureAwait(false);
            entry.State = EntityState.Unchanged;
            if (disabled == 0)
            {
                return IdentityResult.Failed(new IdentityError
                {
                    Code = "user.last_enabled_guard",
                    Description = "At least one enabled user must remain."
                });
            }

            return IdentityResult.Success;
        }

        _db.Users.Update(user);
        return await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户或角色名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">角色名为空或只含空白时抛出</exception>
    /// <exception cref="InvalidOperationException">角色不存在时抛出</exception>
    public async Task AddToRoleAsync(FurionIdentityUser user, string normalizedRoleName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedRoleName);
        var role = await FindRoleAsync(normalizedRoleName, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Role '{normalizedRoleName}' was not found.");
        var tenantId = user.TenantId ?? string.Empty;
        var existing = await _db.UserRoles
            .FirstOrDefaultAsync(link => link.UserId == user.Id && link.RoleId == role.Id && link.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return;
        }

        _db.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = role.Id, TenantId = tenantId });
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户或角色名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">角色名为空或只含空白时抛出</exception>
    public async Task RemoveFromRoleAsync(FurionIdentityUser user, string normalizedRoleName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedRoleName);
        var role = await FindRoleAsync(normalizedRoleName, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return;
        }

        var tenantScope = ResolveTenantScope(user);
        var links = await _db.UserRoles
            .Where(link => link.UserId == user.Id && link.RoleId == role.Id && link.TenantId == tenantScope)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (links.Count == 0)
        {
            return;
        }

        _db.UserRoles.RemoveRange(links);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<IList<string>> GetRolesAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var tenantScope = ResolveTenantScope(user);
        var roleIds = await _db.UserRoles
            .Where(link => link.UserId == user.Id && (link.TenantId == tenantScope || link.TenantId == string.Empty))
            .Select(static link => link.RoleId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (roleIds.Count == 0)
        {
            return [];
        }

        return await _db.Roles
            .Where(role => roleIds.Contains(role.Id))
            .Select(static role => role.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">用户或角色名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">角色名为空或只含空白时抛出</exception>
    public async Task<bool> IsInRoleAsync(FurionIdentityUser user, string normalizedRoleName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedRoleName);
        var role = await FindRoleAsync(normalizedRoleName, cancellationToken).ConfigureAwait(false);
        var tenantScope = ResolveTenantScope(user);
        return role is not null
            && await _db.UserRoles.AnyAsync(
                link => link.UserId == user.Id
                    && link.RoleId == role.Id
                    && (link.TenantId == tenantScope || link.TenantId == string.Empty),
                cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 原生签名不携带租户，多租户下会跨租户返回用户。
    /// 本实现直接拒绝。
    /// 需要按租户读取用户角色时改用 <see cref="IFurionUserDirectory"/>。
    /// </remarks>
    /// <exception cref="NotSupportedException">始终抛出，原生签名无法表达租户范围</exception>
    public Task<IList<FurionIdentityUser>> GetUsersInRoleAsync(string normalizedRoleName, CancellationToken cancellationToken)
        => throw new NotSupportedException("UserManager.GetUsersInRoleAsync cannot express a tenant scope; use IFurionUserDirectory.GetUserRolesAsync or IFurionUserDirectory.GetUsersAsync instead.");

    /// <summary>
    /// 按名称查角色，不区分大小写
    /// </summary>
    /// <param name="normalizedRoleName">规范化后的角色名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色，未找到时为空</returns>
    private async Task<FurionIdentityRole?> FindRoleAsync(string normalizedRoleName, CancellationToken cancellationToken)
    {
        var name = normalizedRoleName.ToUpperInvariant();
        return await _db.Roles.FirstOrDefaultAsync(role => role.Name.ToUpper() == name, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 按用户名刷新规范化列
    /// </summary>
    /// <param name="user">用户实体</param>
    private static void EnsureNormalizedUsername(FurionIdentityUser user)
        => user.NormalizedUsername = user.Username.Trim().ToUpperInvariant();

    /// <summary>
    /// 取用户的角色租户作用域
    /// </summary>
    /// <remarks>
    /// 宿主域用户取空串。
    /// 全局分配的空串角色对任何租户可见，其他租户的分配互不可见。
    /// </remarks>
    /// <param name="user">用户实体</param>
    /// <returns>租户作用域</returns>
    private static string ResolveTenantScope(FurionIdentityUser user) => user.TenantId ?? string.Empty;

    /// <summary>
    /// 保存改动并转成 Identity 结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功或失败结果</returns>
    private async Task<IdentityResult> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return IdentityResult.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            return IdentityResult.Failed(new IdentityError
            {
                Code = "user.concurrent_update",
                Description = "The user was changed by another operation; reload it and retry."
            });
        }
        catch (DbUpdateException)
        {
            return IdentityResult.Failed(new IdentityError
            {
                Code = "user.store_write_failed",
                Description = "The user could not be saved because of a storage conflict; retry the action."
            });
        }
    }
}
