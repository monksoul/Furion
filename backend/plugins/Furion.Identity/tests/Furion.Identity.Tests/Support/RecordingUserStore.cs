// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;

namespace Furion.Identity.Tests.Support;

/// <summary>
/// 记录写入次数的用户存储装饰器
/// </summary>
/// <remarks>
/// 逐方法委托给真实的 EF 用户存储，只统计 CreateAsync/UpdateAsync/DeleteAsync 调用次数。
/// 必须同时实现四个 Identity 用户存储接口，否则 UserManager 会判定对应能力不受支持。
/// </remarks>
internal sealed class RecordingUserStore : IUserStore<FurionIdentityUser>, IUserPasswordStore<FurionIdentityUser>, IUserLockoutStore<FurionIdentityUser>, IUserRoleStore<FurionIdentityUser>
{
    /// <summary>
    /// 被装饰的真实存储
    /// </summary>
    private readonly FurionIdentityUserStore _inner;

    /// <summary>
    /// 创建记录存储
    /// </summary>
    /// <param name="inner">真实 EF 用户存储</param>
    public RecordingUserStore(FurionIdentityUserStore inner) => _inner = inner;

    /// <summary>
    /// 创建调用次数
    /// </summary>
    public int CreateCalls { get; private set; }

    /// <summary>
    /// 更新调用次数
    /// </summary>
    public int UpdateCalls { get; private set; }

    /// <summary>
    /// 删除调用次数
    /// </summary>
    public int DeleteCalls { get; private set; }

    /// <inheritdoc />
    public Task<IdentityResult> CreateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        CreateCalls++;
        return _inner.CreateAsync(user, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IdentityResult> DeleteAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        DeleteCalls++;
        return _inner.DeleteAsync(user, cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _inner.Dispose();

    /// <inheritdoc />
    public Task<FurionIdentityUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) => _inner.FindByIdAsync(userId, cancellationToken);

    /// <inheritdoc />
    public Task<FurionIdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => _inner.FindByNameAsync(normalizedUserName, cancellationToken);

    /// <inheritdoc />
    public Task<string?> GetNormalizedUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetNormalizedUserNameAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<string> GetUserIdAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetUserIdAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<string?> GetUserNameAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetUserNameAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task SetNormalizedUserNameAsync(FurionIdentityUser user, string? normalizedName, CancellationToken cancellationToken) => _inner.SetNormalizedUserNameAsync(user, normalizedName, cancellationToken);

    /// <inheritdoc />
    public Task SetUserNameAsync(FurionIdentityUser user, string? userName, CancellationToken cancellationToken) => _inner.SetUserNameAsync(user, userName, cancellationToken);

    /// <inheritdoc />
    public Task<IdentityResult> UpdateAsync(FurionIdentityUser user, CancellationToken cancellationToken)
    {
        UpdateCalls++;
        return _inner.UpdateAsync(user, cancellationToken);
    }

    /// <inheritdoc />
    public Task<string?> GetPasswordHashAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetPasswordHashAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<bool> HasPasswordAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.HasPasswordAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task SetPasswordHashAsync(FurionIdentityUser user, string? passwordHash, CancellationToken cancellationToken) => _inner.SetPasswordHashAsync(user, passwordHash, cancellationToken);

    /// <inheritdoc />
    public Task<int> GetAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetAccessFailedCountAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<bool> GetLockoutEnabledAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetLockoutEnabledAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<DateTimeOffset?> GetLockoutEndDateAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetLockoutEndDateAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<int> IncrementAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.IncrementAccessFailedCountAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task ResetAccessFailedCountAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.ResetAccessFailedCountAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task SetLockoutEnabledAsync(FurionIdentityUser user, bool enabled, CancellationToken cancellationToken) => _inner.SetLockoutEnabledAsync(user, enabled, cancellationToken);

    /// <inheritdoc />
    public Task SetLockoutEndDateAsync(FurionIdentityUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken) => _inner.SetLockoutEndDateAsync(user, lockoutEnd, cancellationToken);

    /// <inheritdoc />
    public Task AddToRoleAsync(FurionIdentityUser user, string normalizedRoleName, CancellationToken cancellationToken) => _inner.AddToRoleAsync(user, normalizedRoleName, cancellationToken);

    /// <inheritdoc />
    public Task RemoveFromRoleAsync(FurionIdentityUser user, string normalizedRoleName, CancellationToken cancellationToken) => _inner.RemoveFromRoleAsync(user, normalizedRoleName, cancellationToken);

    /// <inheritdoc />
    public Task<IList<string>> GetRolesAsync(FurionIdentityUser user, CancellationToken cancellationToken) => _inner.GetRolesAsync(user, cancellationToken);

    /// <inheritdoc />
    public Task<bool> IsInRoleAsync(FurionIdentityUser user, string normalizedRoleName, CancellationToken cancellationToken) => _inner.IsInRoleAsync(user, normalizedRoleName, cancellationToken);

    /// <inheritdoc />
    public Task<IList<FurionIdentityUser>> GetUsersInRoleAsync(string normalizedRoleName, CancellationToken cancellationToken) => _inner.GetUsersInRoleAsync(normalizedRoleName, cancellationToken);
}
