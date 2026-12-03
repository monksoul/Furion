// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 宿主受管重启结果
/// </summary>
/// <remarks>
/// 重启已受理返回 202，立即失败返回 503 并带出原因。
/// 准备信号前失败时旧实例继续运行，准备后失败不可回滚，旧实例仍会停止。
/// 就绪超时后新进程保留，等待旧实例释放端口后继续启动。
/// </remarks>
/// <param name="Restarted">是否已受理重启</param>
/// <param name="FailureReason">未受理或立即失败的原因，成功时为空</param>
public sealed record FurionSandboxHostRestartResult(bool Restarted, string? FailureReason);
