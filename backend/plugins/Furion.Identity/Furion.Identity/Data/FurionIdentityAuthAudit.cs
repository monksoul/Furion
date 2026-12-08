// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Data;

/// <summary>
/// 登录审计实体
/// </summary>
/// <remarks>
/// 逐条记下登录、锁定、吊销与刷新令牌重放的结果。
/// 账号不存在时用户标识为空。
/// </remarks>
internal sealed class FurionIdentityAuthAudit
{
    /// <summary>
    /// 主键
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 发生时刻，协调世界时 UTC
    /// </summary>
    public DateTime TimestampUtc { get; set; }

    /// <summary>
    /// 认证提供方插件标识，默认空
    /// </summary>
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>
    /// 尝试或命中的用户名，默认空
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// 命中的用户标识，未命中时为空
    /// </summary>
    public int? UserId { get; set; }

    /// <summary>
    /// 当前租户标识，没有时为空
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// 登录结果
    /// </summary>
    public FurionAuthAuditOutcome Outcome { get; set; }

    /// <summary>
    /// 客户端地址，取不到时为空
    /// </summary>
    public string? ClientAddress { get; set; }

    /// <summary>
    /// 操作者用户标识，非管理动作时为空
    /// </summary>
    public int? ActorUserId { get; set; }

    /// <summary>
    /// 管理动作名，非管理动作时为空
    /// </summary>
    public string? Action { get; set; }

    /// <summary>
    /// 操作目标类型，非管理动作时为空
    /// </summary>
    public string? TargetType { get; set; }

    /// <summary>
    /// 操作目标标识，非管理动作时为空
    /// </summary>
    public string? TargetId { get; set; }
}
