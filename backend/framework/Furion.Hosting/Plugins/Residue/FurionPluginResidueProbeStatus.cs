// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 残留探针单次自检结果
/// </summary>
/// <remarks>
/// 报告逐个列出探针是否执行与自检结论。
/// </remarks>
public enum FurionPluginResidueProbeStatus
{
    /// <summary>
    /// 探针没有执行，结果未知，默认值
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 探针完成自检且没有发现残留
    /// </summary>
    Clean = 1,

    /// <summary>
    /// 探针完成自检并报告了残留
    /// </summary>
    Leak = 2,

    /// <summary>
    /// 探针超时、抛异常或没有完成，结果未知
    /// </summary>
    Failed = 3
}
