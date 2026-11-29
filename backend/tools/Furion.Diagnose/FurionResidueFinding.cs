// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnose;

/// <summary>
/// 卸载残留诊断结论
/// </summary>
internal enum FurionResidueVerdict
{
    /// <summary>
    /// 没有存活的插件装载上下文，卸载干净
    /// </summary>
    Clean = 0,

    /// <summary>
    /// 仍有插件装载上下文存活，疑似泄漏
    /// </summary>
    LiveContexts = 1,

    /// <summary>
    /// 采集或分析失败，无法给出结论
    /// </summary>
    Failed = 2,

    /// <summary>
    /// 跳过转储采集，只聚合管理面结论
    /// </summary>
    Skipped = 3,

    /// <summary>
    /// 有存活装载上下文或分析超时，无法定性
    /// </summary>
    /// <remarks>
    /// 补上目标插件标识或缩小分析范围后重跑可得到结论。
    /// </remarks>
    Inconclusive = 4
}

/// <summary>
/// 一条残留根因与修复建议
/// </summary>
/// <param name="Cause">英文根因说明</param>
/// <param name="Fix">英文修复建议</param>
internal sealed record FurionResidueCause(string Cause, string Fix);

/// <summary>
/// 一条锚定装载上下文的 GC 根引用链
/// </summary>
/// <param name="RootDescription">GC 根种类名，未定位到根时为占位文本</param>
/// <param name="Path">从 GC 根到装载上下文的类型名引用链</param>
internal sealed record FurionResidueChain(string RootDescription, IReadOnlyList<string> Path);

/// <summary>
/// 一次卸载残留诊断的完整结果
/// </summary>
internal sealed class FurionResidueFinding
{
    /// <summary>
    /// 初始化诊断结果
    /// </summary>
    /// <param name="verdict">诊断结论</param>
    /// <param name="dumpPath">全量转储路径，默认空</param>
    /// <param name="liveContextCount">仍存活的插件装载上下文数量，默认 0</param>
    /// <param name="chains">定位到的 GC 根引用链，默认空</param>
    /// <param name="causes">归类后的根因与修复建议，默认空</param>
    /// <param name="managementReport">管理面残留报告原文，默认空</param>
    /// <param name="findings">结构化诊断发现，默认空</param>
    /// <param name="failureReason">无法给出结论时的英文原因，默认空</param>
    public FurionResidueFinding(
        FurionResidueVerdict verdict,
        string? dumpPath = null,
        int liveContextCount = 0,
        IReadOnlyList<FurionResidueChain>? chains = null,
        IReadOnlyList<FurionResidueCause>? causes = null,
        string? managementReport = null,
        IReadOnlyList<FurionDiagnosticFinding>? findings = null,
        string? failureReason = null)
    {
        Verdict = verdict;
        DumpPath = dumpPath;
        LiveContextCount = liveContextCount;
        Chains = chains ?? [];
        Causes = causes ?? [];
        ManagementReport = managementReport;
        Findings = findings ?? [];
        FailureReason = failureReason;
    }

    /// <summary>
    /// 诊断结论
    /// </summary>
    public FurionResidueVerdict Verdict { get; }

    /// <summary>
    /// 全量转储路径
    /// </summary>
    public string? DumpPath { get; }

    /// <summary>
    /// 仍存活的插件装载上下文数量
    /// </summary>
    public int LiveContextCount { get; }

    /// <summary>
    /// 定位到的 GC 根引用链
    /// </summary>
    public IReadOnlyList<FurionResidueChain> Chains { get; }

    /// <summary>
    /// 归类后的根因与修复建议
    /// </summary>
    public IReadOnlyList<FurionResidueCause> Causes { get; }

    /// <summary>
    /// 管理面残留报告原文
    /// </summary>
    public string? ManagementReport { get; }

    /// <summary>
    /// 结构化诊断发现
    /// </summary>
    public IReadOnlyList<FurionDiagnosticFinding> Findings { get; }

    /// <summary>
    /// 无法给出结论时的英文原因
    /// </summary>
    public string? FailureReason { get; }
}
