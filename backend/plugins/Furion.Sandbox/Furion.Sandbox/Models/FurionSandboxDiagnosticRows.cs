// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件残留诊断行
/// </summary>
/// <remarks>
/// 残留指插件卸载或升级后仍占用的内存或磁盘资源。
/// 每个插件只保留最近一份报告，宿主重启后清空。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Status">残留状态标识，<c>clean</c> 为已回收，<c>no-load-context</c> 为无进程内装载上下文，<c>restart-pending</c> 为待重启收尾，<c>leak-suspected</c> 为疑似泄漏</param>
/// <param name="CheckedAtUtc">报告生成时刻</param>
/// <param name="StaleBackup">是否留有升级备份目录，为真表示旧版本副本仍在磁盘上，由启动清扫或周期清扫删除</param>
/// <param name="Leaks">已定位的残留持有源</param>
/// <param name="Probes">各探针的检查结果，区分没查和查了干净</param>
/// <param name="SuspectedCauses">可能原因与探针结论</param>
/// <param name="DeepDiagnosisHint">需要深度取证时的下一步提示</param>
public sealed record FurionSandboxResidueRow(
    string PluginId,
    string Status,
    DateTimeOffset CheckedAtUtc,
    bool StaleBackup,
    IReadOnlyList<FurionSandboxResidueLeakRow> Leaks,
    IReadOnlyList<FurionSandboxResidueProbeRow> Probes,
    IReadOnlyList<string> SuspectedCauses,
    string? DeepDiagnosisHint);

/// <summary>
/// 残留持有源行
/// </summary>
/// <param name="Source">持有源标识，如 <c>event-subscriptions</c>、<c>static-caches</c></param>
/// <param name="RetainedCount">仍持有的条目数量，数不清时为空</param>
/// <param name="Recommendation">释放残留的建议</param>
/// <param name="Detail">可读细节，比如具体静态字典字段与命中数量</param>
public sealed record FurionSandboxResidueLeakRow(string Source, int? RetainedCount, string Recommendation, string? Detail);

/// <summary>
/// 残留探针结果行
/// </summary>
/// <param name="Source">持有源标识</param>
/// <param name="Status">探针结果标识，<c>clean</c>、<c>leak</c>、<c>failed</c> 或 <c>unknown</c></param>
public sealed record FurionSandboxResidueProbeRow(string Source, string Status);

/// <summary>
/// 待宿主重启后生效的操作行
/// </summary>
/// <remarks>
/// 卸载、禁用、升级或共享契约换版不能立即生效时记入本行，等宿主重启后执行。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Version">插件版本</param>
/// <param name="Reason">操作原因标识为 unload、disable、upgrade 或 contract</param>
public sealed record FurionSandboxPendingRestartRow(string PluginId, string Version, string Reason);

/// <summary>
/// 待宿主重启后删除的插件文件行
/// </summary>
/// <remarks>
/// 插件文件被占用无法立即删除时记入本行，等宿主重启后删除。
/// </remarks>
/// <param name="PluginId">插件标识</param>
public sealed record FurionSandboxPendingCleanupRow(string PluginId);
