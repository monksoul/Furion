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
internal sealed class FurionIdentityUserStore : IUserStore<FurionIdentityUser>, IUserPasswordStore<FurionIdentityUser>, IUserLockoutStore<FurionIdentityUser>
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

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var deleted = await _db.Users
            .Where(candidate => candidate.Id == user.Id)
            .Where(candidate => !candidate.IsEnabled
                || _db.Users.Any(other => other.TenantId == candidate.TenantId && other.IsEnabled && other.Id != candidate.Id))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        if (deleted == 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            var enabled = await _db.Users
                .AnyAsync(candidate => candidate.Id == user.Id && candidate.IsEnabled, cancellationToken)
                .ConfigureAwait(false);
            return enabled
                ? IdentityResult.Failed(new IdentityError
                {
                    Code = "user.last_enabled_guard",
                    Description = "At least one enabled user must remain."
                })
                : IdentityResult.Success;
        }

        _ = await _db.UserRoles.Where(link => link.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        _ = await _db.RefreshTokens.Where(token => token.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        _ = await _db.UserLogins.Where(login => login.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        var entry = _db.Entry(user);
        if (entry.State is not EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }

        return IdentityResult.Success;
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

    /// <summary>
    /// 按用户名刷新规范化列
    /// </summary>
    /// <param name="user">用户实体</param>
    private static void EnsureNormalizedUsername(FurionIdentityUser user)
        => user.NormalizedUsername = user.Username.Trim().ToUpperInvariant();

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
