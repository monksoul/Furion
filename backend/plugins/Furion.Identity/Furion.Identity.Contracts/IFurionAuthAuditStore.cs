// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 登录审计存储契约
/// </summary>
/// <remarks>
/// 租户标识必须由调用方传入，实现不要自己推断。
/// 身份插件清单里登记为管理面契约，只有管理控制台与提供方自身能解析。
/// </remarks>
public interface IFurionAuthAuditStore
{
    /// <summary>
    /// 追加一条登录审计
    /// </summary>
    /// <param name="entry">审计条目</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取最近登录审计
    /// </summary>
    /// <param name="take">最多返回的行数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按发生时刻倒序的审计条目清单</returns>
    Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// 按租户读取最近登录审计
    /// </summary>
    /// <remarks>
    /// 未重写时直接拒绝，绝不静默忽略租户过滤。
    /// 实现必须先按租户过滤再截断，否则返回条数可能不足。
    /// </remarks>
    /// <param name="take">最多返回的行数</param>
    /// <param name="tenantId">租户标识，空表示不限租户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按发生时刻倒序的审计条目清单</returns>
    /// <exception cref="NotSupportedException">实现未重写本重载时抛出</exception>
    Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, string? tenantId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The audit store must override the tenant-scoped GetRecentAsync overload; silently ignoring the tenant filter can return cross-tenant audit records.");
}
