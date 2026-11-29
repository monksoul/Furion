// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 插件卸载残留诊断报告
/// </summary>
/// <remarks>
/// 卸载或升级残留诊断后生成，说明装载上下文是否已回收、哪处引用没释放。
/// 报告不持久化，宿主重启即清空。
/// </remarks>
public sealed class FurionPluginResidueReport
{
    /// <summary>
    /// 创建残留诊断报告
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="status">残留状态</param>
    /// <param name="checkedAtUtc">生成报告的协调世界时时间</param>
    /// <param name="loadContextReclaimed">装载上下文是否已回收</param>
    /// <param name="leaks">已定位的残留条目，默认空</param>
    /// <param name="suspectedCauses">可能原因与探针结论，默认空</param>
    /// <param name="elapsed">诊断耗时，默认零</param>
    /// <param name="deepDiagnosisHint">dotnet-dump 深度排查提示，默认空</param>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginResidueReport(
        string pluginId,
        FurionPluginResidueStatus status,
        DateTimeOffset checkedAtUtc,
        bool loadContextReclaimed,
        IReadOnlyList<FurionPluginResidueLeak>? leaks = null,
        IReadOnlyList<string>? suspectedCauses = null,
        TimeSpan elapsed = default,
        string? deepDiagnosisHint = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        PluginId = pluginId;
        Status = status;
        CheckedAtUtc = checkedAtUtc;
        LoadContextReclaimed = loadContextReclaimed;
        Leaks = leaks ?? [];
        SuspectedCauses = suspectedCauses ?? [];
        Elapsed = elapsed;
        DeepDiagnosisHint = deepDiagnosisHint;
    }

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 残留状态
    /// </summary>
    public FurionPluginResidueStatus Status { get; }

    /// <summary>
    /// 生成报告的协调世界时时间
    /// </summary>
    public DateTimeOffset CheckedAtUtc { get; }

    /// <summary>
    /// 装载上下文是否已回收
    /// </summary>
    /// <remarks>
    /// 为假表示卸载后仍有引用没有释放，或这个插件没有进程内装载上下文。
    /// 状态为 <see cref="FurionPluginResidueStatus.NoLoadContext"/> 时本属性恒为假。
    /// </remarks>
    public bool LoadContextReclaimed { get; }

    /// <summary>
    /// 已定位的残留条目
    /// </summary>
    /// <remarks>
    /// 没有定位到残留时为空集合。
    /// </remarks>
    public IReadOnlyList<FurionPluginResidueLeak> Leaks { get; }

    /// <summary>
    /// 可能原因与探针结论
    /// </summary>
    /// <remarks>
    /// 没有记录原因时为空集合。
    /// </remarks>
    public IReadOnlyList<string> SuspectedCauses { get; }

    /// <summary>
    /// 诊断耗时
    /// </summary>
    public TimeSpan Elapsed { get; }

    /// <summary>
    /// dotnet-dump 深度排查提示
    /// </summary>
    /// <remarks>
    /// 不需要深度排查时为空。
    /// </remarks>
    public string? DeepDiagnosisHint { get; }

    /// <summary>
    /// 全部探针的自检结果
    /// </summary>
    /// <remarks>
    /// 空集合表示本次诊断没有执行探针，或这个插件不适用回收判定。
    /// 默认空列表。
    /// </remarks>
    public IReadOnlyList<FurionPluginResidueProbeResult> Probes { get; internal set; } = [];

    /// <summary>
    /// 是否留有升级备份目录
    /// </summary>
    /// <remarks>
    /// 这类残留不需要重启宿主，启动清扫与周期清扫会重试删除。
    /// </remarks>
    public bool StaleBackup { get; internal set; }

    /// <summary>
    /// 是否零残留
    /// </summary>
    /// <remarks>
    /// 状态为 <see cref="FurionPluginResidueStatus.Clean"/> 且装载上下文已回收时为真。
    /// </remarks>
    public bool IsClean => Status is FurionPluginResidueStatus.Clean && LoadContextReclaimed;
}
