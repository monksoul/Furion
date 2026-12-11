// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 宿主受管重启结果
/// </summary>
/// <remarks>
/// 重启受理返回 202，500 毫秒内已判定失败返回 503 并带出原因。
/// 准备信号前失败时旧实例继续运行，准备后失败不可回滚，旧实例仍会停止。
/// 交接是否提交见 <see cref="HandoverCommitted" />。
/// </remarks>
/// <param name="Restarted">是否已受理重启</param>
/// <param name="FailureReason">失败原因，成功或仅受理时为空</param>
public sealed record FurionSandboxHostRestartResult(bool Restarted, string? FailureReason)
{
    /// <summary>
    /// 旧实例停机是否已提交
    /// </summary>
    /// <remarks>
    /// 为真且 <see cref="Restarted" /> 为假表示已交接但未确认就绪，调用方不得重试。
    /// 503 响应中两者皆假表示可重试的失败。
    /// 202 受理且本字段为假时交接尚未确认，按 <c>/health</c> 轮询。
    /// </remarks>
    public bool HandoverCommitted { get; init; }

    /// <summary>
    /// 失败稳定码，成功或仅受理时为空
    /// </summary>
    public string? Code { get; init; }
}
