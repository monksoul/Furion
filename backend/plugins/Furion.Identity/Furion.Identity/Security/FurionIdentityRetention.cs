// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域数据保留清理
/// </summary>
/// <remarks>
/// 限频清理已吊销或过期的刷新令牌与超过保留期的登录审计，两表不得无界增长。
/// 清理成功后一小时内不再清理，失败后下一次调用可立即重试。
/// </remarks>
/// <param name="settings">身份插件选项</param>
/// <param name="timeProvider">时钟，空时使用系统时钟，默认空</param>
/// <param name="logger">日志记录器，默认空时不记录清理条数</param>
internal sealed class FurionIdentityRetention(FurionIdentitySettings settings, TimeProvider? timeProvider = null, ILogger<FurionIdentityRetention>? logger = null)
{
    /// <summary>
    /// 两次清理的最小间隔，1 小时
    /// </summary>
    private static readonly TimeSpan s_minimumInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// 保留策略选项
    /// </summary>
    private readonly FurionIdentityOptions _options = settings.Value;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 限频同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 上次清理成功时刻
    /// </summary>
    private DateTimeOffset _lastPrunedAt = DateTimeOffset.MinValue;

    /// <summary>
    /// 按保留策略清理过期数据
    /// </summary>
    /// <remarks>
    /// 同一实例内两次清理至少间隔一小时。
    /// 并发调用可能重复清理。
    /// </remarks>
    /// <param name="db">身份域数据库上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="System.Data.Common.DbException">删除语句执行失败时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌已触发时抛出</exception>
    public async Task PruneAsync(FurionIdentityDbContext db, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        lock (_sync)
        {
            if (now - _lastPrunedAt < s_minimumInterval)
            {
                return;
            }
        }

        var auditCutoff = now.AddDays(-_options.AuthAuditRetentionDays).UtcDateTime;
        var revokedCutoff = now.AddDays(-_options.RefreshTokenLifetimeDays).UtcDateTime;
        var removed = await db.RefreshTokens
            .Where(token => token.ExpiresAt <= now.UtcDateTime
                || (token.RevokedAt != null && token.RevokedAt <= revokedCutoff))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        removed += await db.AuthAudits
            .Where(entry => entry.TimestampUtc < auditCutoff)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        lock (_sync)
        {
            _lastPrunedAt = now;
        }

        logger?.LogInformation("Identity retention pruning removed {RemovedCount} expired row(s).", removed);
    }
}
