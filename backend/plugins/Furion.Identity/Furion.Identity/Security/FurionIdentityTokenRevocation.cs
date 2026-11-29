// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域令牌吊销
/// </summary>
/// <remarks>
/// 自增指定用户的令牌版本，吊销这些用户尚未吊销的刷新令牌。
/// 两处改动一起成功或一起失败。
/// 传入审计存储时按用户各写一条已吊销审计。
/// </remarks>
internal static class FurionIdentityTokenRevocation
{
    /// <summary>
    /// 吊销一批用户的全部令牌
    /// </summary>
    /// <remarks>
    /// 调用方必须先保存之前的实体改动，否则令牌版本自增会被覆盖。
    /// 审计写入失败只记日志，不回滚已提交的吊销。
    /// </remarks>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="userIds">用户标识清单，空清单直接返回</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="audit">登录审计存储，为空时不写审计记录</param>
    /// <param name="clientAddress">客户端地址，取不到时为空</param>
    /// <param name="providerId">审计里的认证提供方标识，默认本地凭据</param>
    /// <param name="logger">日志记录器，默认空时不记录审计失败</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task RevokeAsync(FurionIdentityDbContext db, IReadOnlyList<int> userIds, TimeProvider timeProvider, IFurionAuthAuditStore? audit, string? clientAddress, string providerId = FurionIdentityProviders.Local, ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        var users = await db.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.Username })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var revokedAt = timeProvider.GetUtcNow();
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            await db.Users
                .Where(user => userIds.Contains(user.Id))
                .ExecuteUpdateAsync(setter => setter.SetProperty(user => user.TokenVersion, user => user.TokenVersion + 1), cancellationToken)
                .ConfigureAwait(false);
            await db.RefreshTokens
                .Where(token => userIds.Contains(token.UserId) && token.RevokedAt == null)
                .ExecuteUpdateAsync(setter => setter.SetProperty(token => token.RevokedAt, revokedAt.UtcDateTime), cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (audit is null)
        {
            return;
        }

        foreach (var user in users)
        {
            try
            {
                await audit.RecordAsync(
                    new FurionAuthAuditEntry(revokedAt, providerId, user.Username, user.Id, null, FurionAuthAuditOutcome.Revoked, clientAddress),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger?.LogWarning(exception, "Recording the revoked-token audit entry for user {UserId} failed; the revocation itself is already committed.", user.Id);
            }
        }
    }
}
