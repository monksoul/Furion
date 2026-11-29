// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Security;

/// <summary>
/// 管理操作审计记录
/// </summary>
/// <remarks>
/// 每次管理写操作落一条，成功、拒绝与失败都记。
/// 操作者取已认证用户名，缺少时为 unknown。
/// </remarks>
/// <param name="TimestampUtc">记录时刻</param>
/// <param name="Operator">操作者用户名</param>
/// <param name="Action">动作名</param>
/// <param name="Target">目标标识，取路由的 id、fingerprint 或 key，缺失时为空</param>
/// <param name="Outcome">结果，取 Succeeded、Denied 或 Faulted</param>
/// <param name="StatusCode">落盘时的 HTTP 状态码，可能不同于最终响应</param>
/// <param name="RequestId">请求追踪标识</param>
public sealed record FurionSandboxAuditEntry(
    DateTimeOffset TimestampUtc,
    string Operator,
    string Action,
    string? Target,
    string Outcome,
    int StatusCode,
    string? RequestId);
