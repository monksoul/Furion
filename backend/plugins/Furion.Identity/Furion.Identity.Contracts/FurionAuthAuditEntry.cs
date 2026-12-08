// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 登录审计条目，记录一次登录动作的结果
/// </summary>
/// <remarks>
/// 账号不存在时，用户标识为空。
/// 属性只能在创建对象时赋值。
/// </remarks>
public sealed class FurionAuthAuditEntry
{
    /// <summary>
    /// 构造登录审计条目
    /// </summary>
    /// <param name="timestampUtc">发生时刻，协调世界时 UTC</param>
    /// <param name="providerId">认证提供方插件标识</param>
    /// <param name="username">尝试或命中的用户名</param>
    /// <param name="userId">命中的用户标识，未命中时为空</param>
    /// <param name="tenantId">当前租户标识，没有时为空</param>
    /// <param name="outcome">审计结果</param>
    /// <param name="clientAddress">客户端地址，取不到时为空</param>
    public FurionAuthAuditEntry(DateTimeOffset timestampUtc, string providerId, string username, int? userId, string? tenantId, FurionAuthAuditOutcome outcome, string? clientAddress)
        : this(timestampUtc, providerId, username, userId, tenantId, outcome, clientAddress, null, null, null, null)
    {
    }

    /// <summary>
    /// 构造带管理动作信息的登录审计条目
    /// </summary>
    /// <param name="timestampUtc">发生时刻，协调世界时 UTC</param>
    /// <param name="providerId">认证提供方插件标识</param>
    /// <param name="username">操作者用户名</param>
    /// <param name="userId">命中的用户标识，未命中时为空</param>
    /// <param name="tenantId">当前租户标识，没有时为空</param>
    /// <param name="outcome">审计结果</param>
    /// <param name="clientAddress">客户端地址，取不到时为空</param>
    /// <param name="actorUserId">操作者用户标识，非管理动作时为空</param>
    /// <param name="action">管理动作名，非管理动作时为空</param>
    /// <param name="targetType">操作目标类型，非管理动作时为空</param>
    /// <param name="targetId">操作目标标识，非管理动作时为空</param>
    public FurionAuthAuditEntry(DateTimeOffset timestampUtc, string providerId, string username, int? userId, string? tenantId, FurionAuthAuditOutcome outcome, string? clientAddress,
        int? actorUserId, string? action, string? targetType, string? targetId)
    {
        TimestampUtc = timestampUtc;
        ProviderId = providerId;
        Username = username;
        UserId = userId;
        TenantId = tenantId;
        Outcome = outcome;
        ClientAddress = clientAddress;
        ActorUserId = actorUserId;
        Action = action;
        TargetType = targetType;
        TargetId = targetId;
    }

    /// <summary>
    /// 发生时刻，协调世界时 UTC
    /// </summary>
    public DateTimeOffset TimestampUtc { get; init; }

    /// <summary>
    /// 认证提供方插件标识
    /// </summary>
    public string ProviderId { get; init; }

    /// <summary>
    /// 尝试或命中的用户名
    /// </summary>
    public string Username { get; init; }

    /// <summary>
    /// 命中的用户标识，未命中时为空
    /// </summary>
    public int? UserId { get; init; }

    /// <summary>
    /// 当前租户标识，没有时为空
    /// </summary>
    public string? TenantId { get; init; }

    /// <summary>
    /// 审计结果
    /// </summary>
    public FurionAuthAuditOutcome Outcome { get; init; }

    /// <summary>
    /// 客户端地址，取不到时为空
    /// </summary>
    public string? ClientAddress { get; init; }

    /// <summary>
    /// 操作者用户标识，非管理动作时为空
    /// </summary>
    public int? ActorUserId { get; init; }

    /// <summary>
    /// 管理动作名，非管理动作时为空
    /// </summary>
    public string? Action { get; init; }

    /// <summary>
    /// 操作目标类型，非管理动作时为空
    /// </summary>
    public string? TargetType { get; init; }

    /// <summary>
    /// 操作目标标识，非管理动作时为空
    /// </summary>
    public string? TargetId { get; init; }
}
