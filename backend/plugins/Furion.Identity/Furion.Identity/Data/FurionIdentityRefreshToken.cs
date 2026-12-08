// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 刷新令牌实体
/// </summary>
/// <remarks>
/// 只存散列，明文不落库，吊销后不再可用。
/// </remarks>
internal sealed class FurionIdentityRefreshToken
{
    /// <summary>
    /// 主键
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 归属用户主键
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// 令牌散列，默认空
    /// </summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// 归属租户标识，没有时为空
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// 到期时刻
    /// </summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// 吊销时刻，未吊销时为空
    /// </summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>
    /// 会话首次签发时的绝对到期时刻
    /// </summary>
    /// <remarks>
    /// 轮换时原样继承，不延后，到达后刷新失败。
    /// </remarks>
    public DateTime AbsoluteExpiresAt { get; set; }

    /// <summary>
    /// 重放认领时刻，未认领时为空
    /// </summary>
    /// <remarks>
    /// 已消耗的令牌再次提交时写入，同一令牌只写入一次。
    /// </remarks>
    public DateTime? ReuseReportedAt { get; set; }

    /// <summary>
    /// 签发时客户端指纹，取不到请求时为空
    /// </summary>
    /// <remarks>
    /// 宽限期内重提时比对，跨客户端按重放处置。
    /// </remarks>
    public string? ClientFingerprint { get; set; }
}
