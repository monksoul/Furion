// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 宿主受管重启结果
/// </summary>
/// <remarks>
/// 新实例拉起成功返回 202，失败返回 503 并带出原因。
/// 准备信号前失败时旧实例继续运行，之后的失败需外部重新启动。
/// </remarks>
/// <param name="Restarted">是否已成功拉起新实例</param>
/// <param name="FailureReason">没拉起时的失败原因，成功时为空</param>
public sealed record FurionSandboxHostRestartResult(bool Restarted, string? FailureReason);
