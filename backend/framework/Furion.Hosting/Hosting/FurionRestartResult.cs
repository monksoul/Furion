// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 受管自重启结果
/// </summary>
/// <remarks>
/// 新实例已就绪时为真。
/// 为假时失败原因说明失败位置，旧实例可能已停止。
/// </remarks>
/// <param name="Restarted">是否已成功拉起新实例</param>
/// <param name="FailureReason">拉起失败的原因，成功时为空</param>
public sealed record FurionRestartResult(bool Restarted, string? FailureReason);
