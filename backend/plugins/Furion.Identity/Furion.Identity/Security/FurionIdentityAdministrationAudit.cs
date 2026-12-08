// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Claims;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域管理写操作的审计写入
/// </summary>
/// <remarks>
/// 记录操作者、动作与目标。
/// 写入失败只记日志，不改变管理操作结果。
/// </remarks>
internal static class FurionIdentityAdministrationAudit
{
    /// <summary>
    /// 管理动作的提供方标识
    /// </summary>
    private const string ProviderId = "furion-identity";

    /// <summary>
    /// 记录一条管理写操作审计
    /// </summary>
    /// <param name="audit">登录审计存储，为空时不写</param>
    /// <param name="httpContext">当前 HTTP 上下文，空时操作者与客户端地址为空</param>
    /// <param name="tenant">当前租户，空时租户为空</param>
    /// <param name="timeProvider">时钟，默认空时用系统时钟</param>
    /// <param name="logger">日志记录器，默认空时不记录写入失败</param>
    /// <param name="action">管理动作名</param>
    /// <param name="targetType">操作目标类型</param>
    /// <param name="targetId">操作目标标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task RecordAsync(
        IFurionAuthAuditStore? audit,
        HttpContext? httpContext,
        IFurionTenant? tenant,
        TimeProvider? timeProvider,
        ILogger? logger,
        string action,
        string targetType,
        string? targetId,
        CancellationToken cancellationToken)
    {
        if (audit is null)
        {
            return;
        }

        var principal = httpContext?.User;
        var actorUserId = int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.Integer, CultureInfo.InvariantCulture, out var actorId)
            ? actorId
            : (int?)null;
        try
        {
            await audit.RecordAsync(
                new FurionAuthAuditEntry(
                    (timeProvider ?? TimeProvider.System).GetUtcNow(),
                    ProviderId,
                    principal?.Identity?.Name ?? "unknown",
                    actorUserId,
                    tenant?.TenantId,
                    FurionAuthAuditOutcome.Succeeded,
                    httpContext?.Connection.RemoteIpAddress?.ToString(),
                    actorUserId,
                    action,
                    targetType,
                    targetId),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(exception, "Recording the administration audit action {Action} on {TargetType} failed; the management operation itself already completed.", action, targetType);
        }
    }
}
