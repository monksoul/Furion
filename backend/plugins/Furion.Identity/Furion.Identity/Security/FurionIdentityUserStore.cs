// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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
    /// 删除最后一个启用管理员时返回失败结果，错误码为 <c>user.last_admin_guard</c>。
    /// </remarks>
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var deletable = _db.Users
            .Where(candidate => candidate.Id == user.Id)
            .Where(candidate => !candidate.IsEnabled
                || _db.Users.Any(other => other.TenantId == candidate.TenantId && other.IsEnabled && other.Id != candidate.Id));
        if (await GetAdministratorRoleIdAsync(cancellationToken).ConfigureAwait(false) is { } administratorRole)
        {
            deletable = deletable.Where(candidate =>
                !_db.UserRoles.Any(link => link.UserId == candidate.Id && link.RoleId == administratorRole && link.TenantId == string.Empty)
                || _db.UserRoles.Any(link => link.RoleId == administratorRole && link.UserId != candidate.Id && link.TenantId == string.Empty
                    && _db.Users.Any(other => other.Id == link.UserId && other.IsEnabled)));
        }

        var deleted = await deletable.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        if (deleted == 0)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            var enabled = await _db.Users
                .AnyAsync(candidate => candidate.Id == user.Id && candidate.IsEnabled, cancellationToken)
                .ConfigureAwait(false);
            if (!enabled)
            {
                return IdentityResult.Success;
            }

            return await IsLastAdministratorAsync(user.Id, cancellationToken).ConfigureAwait(false)
                ? LastAdministratorFailure()
                : IdentityResult.Failed(new IdentityError
                {
                    Code = "user.last_enabled_guard",
                    Description = "At least one enabled user must remain."
                });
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
    /// 停用租户最后一个启用用户时返回 <c>user.last_enabled_guard</c>。
    /// 停用最后一个启用管理员时返回 <c>user.last_admin_guard</c>。
    /// 更新资料时不写口令散列与失败计数。
    /// 并发冲突返回 <c>user.concurrent_update</c> 或 <c>user.store_write_failed</c>。
    /// </remarks>
    /// <exception cref="ArgumentNullException">用户为空时抛出</exception>
    public async Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        EnsureNormalizedUsername(user);
        var entry = _db.Entry(user);
        if (entry.State is EntityState.Detached)
        {
            var stored = await _db.Users.AsNoTracking()
                .FirstOrDefaultAsync(candidate => candidate.Id == user.Id, cancellationToken)
                .ConfigureAwait(false);
            if (stored is null)
            {
                return ConcurrentUpdateFailure();
            }

            _db.Users.Attach(user);
            entry = _db.Entry(user);
            entry.OriginalValues.SetValues(stored);
        }

        var originallyEnabled = entry.OriginalValues[nameof(FurionIdentityUser.IsEnabled)] is bool value ? value : user.IsEnabled;
        if (originallyEnabled && !user.IsEnabled)
        {
            var targetTenantScope = _db.Users.Where(candidate => candidate.TenantId == user.TenantId);
            var disabling = FurionIdentityUserDisabling.Guarded(targetTenantScope, user.Id);
            if (await GetAdministratorRoleIdAsync(cancellationToken).ConfigureAwait(false) is { } administratorRole)
            {
                disabling = disabling.Where(candidate =>
                    !_db.UserRoles.Any(link => link.UserId == candidate.Id && link.RoleId == administratorRole && link.TenantId == string.Empty)
                    || _db.UserRoles.Any(link => link.RoleId == administratorRole && link.UserId != candidate.Id && link.TenantId == string.Empty
                        && _db.Users.Any(other => other.Id == link.UserId && other.IsEnabled)));
            }

            var disabled = await disabling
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
                var stillEnabled = await _db.Users.AsNoTracking()
                    .AnyAsync(candidate => candidate.Id == user.Id && candidate.IsEnabled, cancellationToken)
                    .ConfigureAwait(false);
                return stillEnabled && await IsLastAdministratorAsync(user.Id, cancellationToken).ConfigureAwait(false)
                    ? LastAdministratorFailure()
                    : IdentityResult.Failed(new IdentityError
                    {
                        Code = "user.last_enabled_guard",
                        Description = "At least one enabled user must remain."
                    });
            }

            return IdentityResult.Success;
        }

        var originalTokenVersion = entry.Property(candidate => candidate.TokenVersion).OriginalValue;
        var profileChanges = ChangedProfileColumns(entry, user);
        var credentialChanges = ChangedCredentialColumns(entry, user);
        if (profileChanges.Count == 0 && credentialChanges.Count == 0)
        {
            return IdentityResult.Success;
        }

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction ? await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        try
        {
            foreach (var column in profileChanges)
            {
                if (await UpdateProfileColumnAsync(column, user, originalTokenVersion, cancellationToken).ConfigureAwait(false) == 0)
                {
                    if (ownsTransaction)
                    {
                        await transaction!.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    }

                    return ConcurrentUpdateFailure();
                }

                entry.Property(column).OriginalValue = entry.Property(column).CurrentValue;
            }

            if (credentialChanges.Count > 0)
            {
                foreach (var column in credentialChanges)
                {
                    entry.Property(column).IsModified = true;
                }

                var saved = await SaveAsync(cancellationToken).ConfigureAwait(false);
                if (!saved.Succeeded)
                {
                    if (ownsTransaction)
                    {
                        await transaction!.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    }

                    return saved;
                }
            }

            if (ownsTransaction)
            {
                await transaction!.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return IdentityResult.Success;
        }
        catch (DbUpdateException)
        {
            if (ownsTransaction)
            {
                await transaction!.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }

            return StoreWriteFailure();
        }
    }

    /// <summary>
    /// 变化的资料列
    /// </summary>
    /// <param name="entry">用户实体跟踪项</param>
    /// <param name="user">用户实体</param>
    /// <returns>变化的资料列名</returns>
    private static List<string> ChangedProfileColumns(EntityEntry<FurionIdentityUser> entry, FurionIdentityUser user)
    {
        var columns = new List<string>(5);
        if (!string.Equals(user.Username, (string?)entry.OriginalValues[nameof(FurionIdentityUser.Username)], StringComparison.Ordinal))
        {
            columns.Add(nameof(FurionIdentityUser.Username));
        }

        if (!string.Equals(user.NormalizedUsername, (string?)entry.OriginalValues[nameof(FurionIdentityUser.NormalizedUsername)], StringComparison.Ordinal))
        {
            columns.Add(nameof(FurionIdentityUser.NormalizedUsername));
        }

        if (!string.Equals(user.DisplayName, (string?)entry.OriginalValues[nameof(FurionIdentityUser.DisplayName)], StringComparison.Ordinal))
        {
            columns.Add(nameof(FurionIdentityUser.DisplayName));
        }

        if (!string.Equals(user.Email, (string?)entry.OriginalValues[nameof(FurionIdentityUser.Email)], StringComparison.Ordinal))
        {
            columns.Add(nameof(FurionIdentityUser.Email));
        }

        if (user.IsEnabled != entry.Property(candidate => candidate.IsEnabled).OriginalValue)
        {
            columns.Add(nameof(FurionIdentityUser.IsEnabled));
        }

        return columns;
    }

    /// <summary>
    /// 变化的凭据列
    /// </summary>
    /// <param name="entry">用户实体跟踪项</param>
    /// <param name="user">用户实体</param>
    /// <returns>变化的凭据列名</returns>
    private static List<string> ChangedCredentialColumns(EntityEntry<FurionIdentityUser> entry, FurionIdentityUser user)
    {
        var columns = new List<string>(4);
        if (!string.Equals(user.PasswordHash, entry.Property(candidate => candidate.PasswordHash).OriginalValue, StringComparison.Ordinal))
        {
            columns.Add(nameof(FurionIdentityUser.PasswordHash));
        }

        if (user.MustChangePassword != entry.Property(candidate => candidate.MustChangePassword).OriginalValue)
        {
            columns.Add(nameof(FurionIdentityUser.MustChangePassword));
        }

        if (user.LockoutEnd != entry.Property(candidate => candidate.LockoutEnd).OriginalValue)
        {
            columns.Add(nameof(FurionIdentityUser.LockoutEnd));
        }

        if (user.AccessFailedCount != entry.Property(candidate => candidate.AccessFailedCount).OriginalValue)
        {
            columns.Add(nameof(FurionIdentityUser.AccessFailedCount));
        }

        return columns;
    }

    /// <summary>
    /// 单个资料列更新
    /// </summary>
    /// <remarks>
    /// 令牌版本不一致时不写入。
    /// </remarks>
    /// <param name="column">资料列名</param>
    /// <param name="user">用户实体</param>
    /// <param name="originalTokenVersion">加载时的令牌版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入行数</returns>
    /// <exception cref="ArgumentOutOfRangeException">列名不是可写资料列时抛出</exception>
    private Task<int> UpdateProfileColumnAsync(string column, FurionIdentityUser user, int originalTokenVersion, CancellationToken cancellationToken)
    {
        var guarded = _db.Users
            .Where(candidate => candidate.Id == user.Id && candidate.TokenVersion == originalTokenVersion);
        return column switch
        {
            nameof(FurionIdentityUser.Username) => guarded.ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.Username, user.Username), cancellationToken),
            nameof(FurionIdentityUser.NormalizedUsername) => guarded.ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.NormalizedUsername, user.NormalizedUsername), cancellationToken),
            nameof(FurionIdentityUser.DisplayName) => guarded.ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.DisplayName, user.DisplayName), cancellationToken),
            nameof(FurionIdentityUser.Email) => guarded.ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.Email, user.Email), cancellationToken),
            nameof(FurionIdentityUser.IsEnabled) => guarded.ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.IsEnabled, user.IsEnabled), cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, "The user column is not a profile column.")
        };
    }

    /// <summary>
    /// 并发更新失败结果
    /// </summary>
    /// <returns>失败结果</returns>
    private static IdentityResult ConcurrentUpdateFailure() => IdentityResult.Failed(new IdentityError
    {
        Code = "user.concurrent_update",
        Description = "The user was changed by another operation; reload it and retry."
    });

    /// <summary>
    /// 存储写入失败结果
    /// </summary>
    /// <returns>失败结果</returns>
    private static IdentityResult StoreWriteFailure() => IdentityResult.Failed(new IdentityError
    {
        Code = "user.store_write_failed",
        Description = "The user could not be saved because of a storage conflict; retry the action."
    });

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

    /// <summary>
    /// 最后一个启用管理员受保护时的失败结果
    /// </summary>
    /// <returns>失败结果</returns>
    private static IdentityResult LastAdministratorFailure() => IdentityResult.Failed(new IdentityError
    {
        Code = "user.last_admin_guard",
        Description = "At least one enabled administrator must remain."
    });

    /// <summary>
    /// 读取宿主域内置管理员角色的标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色标识，没有内置管理员角色时为空</returns>
    private Task<int?> GetAdministratorRoleIdAsync(CancellationToken cancellationToken) => _db.Roles.AsNoTracking()
        .Where(role => role.Name == FurionIdentityBootstrapper.BuiltInAdminRoleName)
        .Select(role => (int?)role.Id)
        .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// 判断用户是不是最后一个启用管理员
    /// </summary>
    /// <remarks>
    /// 只看宿主域的内置管理员角色。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是最后一个启用管理员时为真</returns>
    private async Task<bool> IsLastAdministratorAsync(int userId, CancellationToken cancellationToken)
    {
        if (await GetAdministratorRoleIdAsync(cancellationToken).ConfigureAwait(false) is not { } administratorRole)
        {
            return false;
        }

        var holds = await _db.UserRoles.AsNoTracking()
            .AnyAsync(link => link.UserId == userId && link.RoleId == administratorRole && link.TenantId == string.Empty, cancellationToken)
            .ConfigureAwait(false);
        if (!holds)
        {
            return false;
        }

        return !await _db.UserRoles.AsNoTracking()
            .Where(link => link.RoleId == administratorRole && link.UserId != userId && link.TenantId == string.Empty)
            .Join(_db.Users.Where(candidate => candidate.IsEnabled), link => link.UserId, candidate => candidate.Id, (_, _) => true)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
