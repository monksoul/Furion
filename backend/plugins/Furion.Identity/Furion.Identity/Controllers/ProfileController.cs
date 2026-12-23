// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Models;
using Furion.Identity.Security;
using Furion.Mvc;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Controllers;

/// <summary>
/// 当前登录用户的自助接口
/// </summary>
/// <remarks>
/// 只对令牌对应的本人账号生效，不需要 <c>users.*</c> 权限，但必须已认证。
/// 改密要先验当前口令，校验计入登录失败限流并写登录审计。
/// </remarks>
/// <param name="userManager">用户管理器</param>
/// <param name="tokenRevoker">令牌吊销服务</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="db">身份域数据库上下文</param>
/// <param name="throttle">登录失败限流，默认空表示不限流</param>
/// <param name="audit">登录审计存储，默认空表示不落审计</param>
/// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
/// <param name="logger">日志记录器，默认空表示不记录审计失败</param>
[FurionController]
[Route("profile")]
[Authorize(Policy = FurionDefaults.FurionPolicyName)]
public sealed class ProfileController(
    UserManager<FurionIdentityUser> userManager,
    IFurionTokenRevoker tokenRevoker,
    IHttpContextAccessor httpContextAccessor,
    FurionIdentityDbContext db,
    IFurionIdentityLoginThrottle? throttle = null,
    IFurionAuthAuditStore? audit = null,
    TimeProvider? timeProvider = null,
    ILogger<ProfileController>? logger = null)
{
    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 自助修改当前账号口令
    /// </summary>
    /// <remarks>
    /// 当前口令正确、新口令满足策略才写入。
    /// 当前口令错误计入登录失败限流并写失败审计，限流锁定期间直接拒绝。
    /// 写入成功后清除必须先修改口令标记，吊销本人全部旧令牌，其他会话立即失效。
    /// </remarks>
    /// <param name="request">改密请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，取不到本人账号返回 401</returns>
    /// <exception cref="FurionIdentityException">当前口令错误、新口令不合策略或并发冲突时抛出</exception>
    [HttpPost("password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await ResolveCurrentUserAsync(cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return new UnauthorizedResult();
        }

        var clientAddress = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        if (throttle is not null && await throttle.IsLockedAsync(user.Username, clientAddress, cancellationToken).ConfigureAwait(false))
        {
            await RecordAuditAsync(user, FurionAuthAuditOutcome.LockedOut, clientAddress, cancellationToken).ConfigureAwait(false);
            throw FurionIdentityException.CurrentPasswordIncorrect();
        }

        var mustChangePassword = user.MustChangePassword;
        if (mustChangePassword)
        {
            user.MustChangePassword = false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var updated = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword).ConfigureAwait(false);
        if (!updated.Succeeded)
        {
            user.MustChangePassword = mustChangePassword;
            if (updated.Errors.Any(static error => error.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
            {
                if (throttle is not null)
                {
                    await throttle.RecordFailureAsync(user.Username, clientAddress, cancellationToken).ConfigureAwait(false);
                }

                await RecordAuditAsync(user, FurionAuthAuditOutcome.Failed, clientAddress, cancellationToken).ConfigureAwait(false);
                throw FurionIdentityException.CurrentPasswordIncorrect();
            }

            if (updated.Errors.Any(static error => error.Code is "user.concurrent_update" or "user.store_write_failed"))
            {
                throw FurionIdentityException.ConcurrentUpdate();
            }

            throw FurionIdentityException.PasswordPolicyViolated(string.Join("; ", updated.Errors.Select(static error => error.Description)));
        }

        await tokenRevoker.RevokeAllAsync(user.Id.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (throttle is not null)
        {
            await throttle.ResetAsync(user.Username, cancellationToken).ConfigureAwait(false);
        }

        await RecordAuditAsync(user, FurionAuthAuditOutcome.Succeeded, clientAddress, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 自助更新当前账号资料
    /// </summary>
    /// <remarks>
    /// 只改显示名与邮箱，不改用户名、口令与启用状态。
    /// 显示名为空、邮箱格式不对或超出长度时拒绝。
    /// </remarks>
    /// <param name="request">资料更新请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功返回 204，取不到本人账号返回 401</returns>
    /// <exception cref="FurionIdentityException">资料不合法或并发冲突时抛出</exception>
    [HttpPut]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await ResolveCurrentUserAsync(cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return new UnauthorizedResult();
        }

        var displayName = request.DisplayName is null ? string.Empty : request.DisplayName.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (displayName.Length is 0 or > 64)
        {
            throw FurionIdentityException.UserValidationFailed("The display name must be between 1 and 64 characters.");
        }

        if (email is not null && (email.Length > 256 || !new EmailAddressAttribute().IsValid(email)))
        {
            throw FurionIdentityException.UserValidationFailed("The email address is not valid.");
        }

        user.DisplayName = displayName;
        user.Email = email;
        var updated = await userManager.UpdateAsync(user).ConfigureAwait(false);
        if (!updated.Succeeded)
        {
            if (updated.Errors.Any(static error => error.Code is "user.concurrent_update" or "user.store_write_failed"))
            {
                throw FurionIdentityException.ConcurrentUpdate();
            }

            throw FurionIdentityException.UserValidationFailed(string.Join("; ", updated.Errors.Select(static error => error.Description)));
        }

        return new NoContentResult();
    }

    /// <summary>
    /// 追加一条改密审计，写入失败只记告警
    /// </summary>
    /// <param name="user">当前用户</param>
    /// <param name="outcome">审计结果</param>
    /// <param name="clientAddress">客户端地址，取不到时为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    private Task RecordAuditAsync(FurionIdentityUser user, FurionAuthAuditOutcome outcome, string? clientAddress, CancellationToken cancellationToken)
    {
        if (audit is null)
        {
            return Task.CompletedTask;
        }

        return FurionIdentityAudit.TryRecordAsync(
            audit,
            new FurionAuthAuditEntry(
                _timeProvider.GetUtcNow(),
                FurionIdentityProviders.Local,
                user.Username,
                user.Id,
                user.TenantId,
                outcome,
                clientAddress),
            logger ?? NullLogger<ProfileController>.Instance,
            cancellationToken);
    }

    /// <summary>
    /// 取令牌对应的当前用户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>当前用户，取不到时为空</returns>
    private async Task<FurionIdentityUser?> ResolveCurrentUserAsync(CancellationToken cancellationToken)
    {
        var identifier = httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(identifier, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return null;
        }

        return await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
    }
}
