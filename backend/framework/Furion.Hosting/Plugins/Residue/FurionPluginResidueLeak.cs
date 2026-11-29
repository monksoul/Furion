// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 一处仍持有被卸载插件引用的残留
/// </summary>
/// <remarks>
/// 说明残留来自哪个子系统、还有多少条以及怎么释放。
/// 面向插件开发者阅读，不参与程序判断。
/// </remarks>
public sealed class FurionPluginResidueLeak
{
    /// <summary>
    /// 创建一处残留说明
    /// </summary>
    /// <param name="source">持有源标识，取 <see cref="FurionPluginResidueSources"/> 的常量或自定义名</param>
    /// <param name="recommendation">修复建议，英文一句话说明怎么释放</param>
    /// <param name="retainedCount">仍持有的条目数量，数不清时为空，默认空</param>
    /// <param name="detail">可读细节，默认空</param>
    /// <exception cref="ArgumentException">持有源或修复建议为空或只含空白时抛出</exception>
    public FurionPluginResidueLeak(string source, string recommendation, int? retainedCount = null, string? detail = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(recommendation);
        Source = source;
        Recommendation = recommendation;
        RetainedCount = retainedCount;
        Detail = detail;
    }

    /// <summary>
    /// 持有源标识
    /// </summary>
    /// <remarks>
    /// 内置取值见 <see cref="FurionPluginResidueSources"/>。
    /// </remarks>
    public string Source { get; }

    /// <summary>
    /// 仍持有的条目数量
    /// </summary>
    /// <remarks>
    /// 数不清时为空。
    /// </remarks>
    public int? RetainedCount { get; }

    /// <summary>
    /// 可读细节
    /// </summary>
    /// <remarks>
    /// 没有补充信息时为空。
    /// </remarks>
    public string? Detail { get; }

    /// <summary>
    /// 修复建议
    /// </summary>
    /// <remarks>
    /// 英文一句话，说明怎么释放残留引用。
    /// </remarks>
    public string Recommendation { get; }
}
