// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Logging;

namespace Furion.Identity.Security;

/// <summary>
/// 身份审计写入
/// </summary>
/// <remarks>
/// 写入失败不改变调用方的业务结论，只记警告。
/// </remarks>
internal static class FurionIdentityAudit
{
    /// <summary>
    /// 尝试追加一条审计
    /// </summary>
    /// <remarks>
    /// 写入异常记警告后吞掉，取消异常照常抛出。
    /// </remarks>
    /// <param name="audit">审计存储</param>
    /// <param name="entry">审计条目</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">审计存储、条目或日志记录器为空时抛出</exception>
    internal static async Task TryRecordAsync(IFurionAuthAuditStore audit, FurionAuthAuditEntry entry, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(logger);
        try
        {
            await audit.RecordAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Failed to persist the authentication audit entry; the sign-in result is unaffected.");
        }
    }
}
