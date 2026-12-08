// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel;
using System.Globalization;

namespace Furion.Identity.Security;

/// <summary>
/// 用户账号管理写入口
/// </summary>
/// <remarks>
/// 内部实现类型，不属于插件契约公开面。
/// 创建、改资料与启停、删除、口令重置全部经 <see cref="UserManager{TUser}" />。
/// 重置成功与停用账号都会吊销全部令牌，重置成功也会复位登录限流。
/// </remarks>
/// <param name="userManager">原生用户管理器</param>
/// <param name="db">身份域数据库上下文，与用户管理器同一作用域</param>
/// <param name="tokenRevoker">令牌吊销服务</param>
/// <param name="loginThrottle">登录失败限流，默认空时不复位限流</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class FurionIdentityAccountService(
    UserManager<FurionIdentityUser> userManager,
    FurionIdentityDbContext db,
    IFurionTokenRevoker tokenRevoker,
    IFurionIdentityLoginThrottle? loginThrottle = null)
{
    /// <summary>
    /// 创建用户
    /// </summary>
    /// <param name="username">用户名</param>
    /// <param name="displayName">显示名</param>
    /// <param name="email">邮箱，可空</param>
    /// <param name="password">明文口令</param>
    /// <param name="tenantId">租户标识，空表示宿主域用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新用户标识</returns>
    /// <exception cref="FurionIdentityException">用户校验器、口令策略或存储写入失败时抛出</exception>
    public async Task<int> CreateAsync(string username, string displayName, string? email, string password, string? tenantId, CancellationToken cancellationToken = default)
    {
        var user = new FurionIdentityUser
        {
            Username = username,
            DisplayName = displayName,
            Email = email,
            TenantId = string.IsNullOrEmpty(tenantId) ? null : tenantId,
            IsEnabled = true
        };

        var result = await userManager.CreateAsync(user, password).ConfigureAwait(false);
        return !result.Succeeded ? throw MapFailure(result, username) : user.Id;
    }

    /// <summary>
    /// 更新用户资料与启停状态
    /// </summary>
    /// <remarks>
    /// 停用账号与令牌吊销在同一个事务里，任一步失败都回滚。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="displayName">显示名</param>
    /// <param name="email">邮箱，可空</param>
    /// <param name="isEnabled">是否启用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户存在并更新成功返回真，找不到返回假</returns>
    /// <exception cref="FurionIdentityException">停用租户内最后一个启用账号、并发更新或存储写入失败时抛出</exception>
    public async Task<bool> UpdateAsync(int userId, string? tenantId, string displayName, string? email, bool isEnabled, CancellationToken cancellationToken = default)
    {
        var user = await FindScopedAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        var wasEnabled = user.IsEnabled;
        user.DisplayName = displayName;
        user.Email = email;
        user.IsEnabled = isEnabled;
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        var result = await userManager.UpdateAsync(user).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw MapFailure(result, user.Username);
        }

        if (wasEnabled && !isEnabled)
        {
            await tokenRevoker.RevokeAllAsync(userId.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        }

        if (ownsTransaction)
        {
            await transaction!.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>
    /// 删除用户及其关联数据
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户存在并删除成功返回真，找不到返回假</returns>
    /// <exception cref="FurionIdentityException">并发更新或存储写入失败时抛出</exception>
    public async Task<bool> DeleteAsync(int userId, string? tenantId, CancellationToken cancellationToken = default)
    {
        var user = await FindScopedAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        var result = await userManager.DeleteAsync(user).ConfigureAwait(false);
        return !result.Succeeded ? throw MapFailure(result, user.Username) : true;
    }

    /// <summary>
    /// 管理员重置用户口令
    /// </summary>
    /// <remarks>
    /// 口令策略校验、写入与令牌吊销在同一事务里，任一步失败都回滚。
    /// 成功后标记必须先修改口令，清除锁定与失败计数，吊销全部令牌并复位登录限流。
    /// </remarks>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="newPassword">新明文口令</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户存在并重置成功返回真，找不到返回假</returns>
    /// <exception cref="FurionIdentityException">口令策略、并发更新或存储写入失败时抛出</exception>
    public async Task<bool> ResetPasswordAsync(int userId, string? tenantId, string newPassword, CancellationToken cancellationToken = default)
    {
        var user = await FindScopedAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, newPassword).ConfigureAwait(false);
            if (!validation.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw MapPasswordFailure(validation);
            }
        }

        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, newPassword);
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        user.MustChangePassword = true;
        var updated = await userManager.UpdateAsync(user).ConfigureAwait(false);
        if (!updated.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw FurionIdentityException.StoreWriteFailed("the new password hash could not be persisted during the password reset");
        }

        await tokenRevoker.RevokeAllAsync(userId.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (loginThrottle is not null)
        {
            await loginThrottle.ResetAsync(user.Username, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>
    /// 按租户范围加载被跟踪的用户
    /// </summary>
    /// <param name="userId">用户标识</param>
    /// <param name="tenantId">租户标识，空表示不按租户过滤</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户实体，找不到时为空</returns>
    private async Task<FurionIdentityUser?> FindScopedAsync(int userId, string? tenantId, CancellationToken cancellationToken)
    {
        var query = db.Users.AsQueryable();
        if (!string.IsNullOrEmpty(tenantId))
        {
            query = query.Where(user => user.TenantId == tenantId);
        }

        return await query.FirstOrDefaultAsync(user => user.Id == userId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 把身份失败结果映射成冻结业务码
    /// </summary>
    /// <remarks>
    /// 口令失败回口令策略码，重名、并发、最后启用账号与存储写入各有独立码。
    /// 其余用户校验器失败回用户校验码。
    /// </remarks>
    /// <param name="result">身份结果</param>
    /// <param name="username">请求里的用户名</param>
    /// <returns>身份域业务异常</returns>
    private static FurionIdentityException MapFailure(IdentityResult result, string username)
    {
        var descriptions = string.Join("; ", result.Errors.Select(static error => error.Description));
        var codes = result.Errors.Select(static error => error.Code).ToArray();
        if (codes.Any(static code => code.StartsWith("Password", StringComparison.Ordinal)))
        {
            return FurionIdentityException.PasswordPolicyViolated(descriptions);
        }

        if (codes.Contains("DuplicateUserName", StringComparer.Ordinal))
        {
            return FurionIdentityException.UsernameConflict(username);
        }

        if (codes.Contains("user.last_enabled_guard", StringComparer.Ordinal))
        {
            return FurionIdentityException.LastEnabledGuard();
        }

        if (codes.Contains("user.last_admin_guard", StringComparer.Ordinal))
        {
            return FurionIdentityException.LastAdminGuard();
        }

        if (codes.Contains("user.concurrent_update", StringComparer.Ordinal))
        {
            return FurionIdentityException.ConcurrentUpdate();
        }

        return codes.Contains("user.store_write_failed", StringComparer.Ordinal) ? FurionIdentityException.StoreWriteFailed(descriptions) : FurionIdentityException.UserValidationFailed(descriptions);
    }

    /// <summary>
    /// 把口令重置失败结果映射成冻结业务码
    /// </summary>
    /// <remarks>
    /// 并发更新与存储写入失败各回对应异常，其余一律回口令策略异常。
    /// </remarks>
    /// <param name="result">身份结果</param>
    /// <returns>身份域业务异常</returns>
    private static FurionIdentityException MapPasswordFailure(IdentityResult result)
    {
        var descriptions = string.Join("; ", result.Errors.Select(static error => error.Description));
        var codes = result.Errors.Select(static error => error.Code).ToArray();
        if (codes.Contains("user.concurrent_update", StringComparer.Ordinal))
        {
            return FurionIdentityException.ConcurrentUpdate();
        }

        return codes.Contains("user.store_write_failed", StringComparer.Ordinal) ? FurionIdentityException.StoreWriteFailed(descriptions) : FurionIdentityException.PasswordPolicyViolated(descriptions);
    }
}
