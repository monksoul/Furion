// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 一处残留探针及其自检结果
/// </summary>
public sealed class FurionPluginResidueProbeResult
{
    /// <summary>
    /// 创建探针自检结果
    /// </summary>
    /// <param name="source">持有源稳定标识</param>
    /// <param name="status">自检结果</param>
    /// <exception cref="ArgumentException">持有源为空或只含空白时抛出</exception>
    public FurionPluginResidueProbeResult(string source, FurionPluginResidueProbeStatus status)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        Source = source;
        Status = status;
    }

    /// <summary>
    /// 持有源稳定标识
    /// </summary>
    public string Source { get; }

    /// <summary>
    /// 自检结果
    /// </summary>
    public FurionPluginResidueProbeStatus Status { get; }
}
