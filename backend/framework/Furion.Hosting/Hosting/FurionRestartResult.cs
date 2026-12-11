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
public sealed record FurionRestartResult(bool Restarted, string? FailureReason)
{
    /// <summary>
    /// 旧实例停机是否已提交
    /// </summary>
    /// <remarks>
    /// 新实例报告准备信号后为真。
    /// 为真且 <see cref="Restarted" /> 为假表示已交接但未确认就绪，调用方不得重试。
    /// </remarks>
    public bool HandoverCommitted { get; init; }

    /// <summary>
    /// 失败稳定码，成功时为空
    /// </summary>
    public string? Code { get; init; }
}
