// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 一次残留探针的结构化自检结局
/// </summary>
/// <remarks>
/// 表示确认干净、确认残留与自检未完成三种结局。
/// </remarks>
public sealed class FurionPluginResidueProbeOutcome
{
    /// <summary>
    /// 初始化结构化自检结局
    /// </summary>
    /// <param name="status">探针自检状态</param>
    /// <param name="leak">命中时的残留条目</param>
    /// <param name="detail">无法完成时的原因</param>
    private FurionPluginResidueProbeOutcome(
        FurionPluginResidueProbeStatus status,
        FurionPluginResidueLeak? leak,
        string? detail)
    {
        Status = status;
        Leak = leak;
        Detail = detail;
    }

    /// <summary>
    /// 完整自检且未发现残留
    /// </summary>
    public static FurionPluginResidueProbeOutcome Clean { get; } =
        new(FurionPluginResidueProbeStatus.Clean, null, null);

    /// <summary>
    /// 探针自检状态
    /// </summary>
    public FurionPluginResidueProbeStatus Status { get; }

    /// <summary>
    /// 命中时的残留条目，没有命中时为空
    /// </summary>
    public FurionPluginResidueLeak? Leak { get; }

    /// <summary>
    /// 无法完成自检时的原因，其他状态为空
    /// </summary>
    public string? Detail { get; }

    /// <summary>
    /// 创建发现残留的结构化结局
    /// </summary>
    /// <param name="leak">残留条目</param>
    /// <returns>发现残留状态的结局</returns>
    /// <exception cref="ArgumentNullException">残留条目为空时抛出</exception>
    public static FurionPluginResidueProbeOutcome FromLeak(FurionPluginResidueLeak leak)
    {
        ArgumentNullException.ThrowIfNull(leak);
        return new(FurionPluginResidueProbeStatus.Leak, leak, null);
    }

    /// <summary>
    /// 创建结果未知的结局
    /// </summary>
    /// <param name="detail">无法完成的原因</param>
    /// <returns>未知状态的结局</returns>
    /// <exception cref="ArgumentNullException">说明为 null 时抛出</exception>
    /// <exception cref="ArgumentException">说明为空或只含空白时抛出</exception>
    public static FurionPluginResidueProbeOutcome Incomplete(string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return new(FurionPluginResidueProbeStatus.Unknown, null, detail);
    }
}
