// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnose;

/// <summary>
/// 诊断工具的稳定错误码与发现码
/// </summary>
/// <remarks>
/// 诊断发现与命令行失败输出都带这里的码值，发布后不再更改。
/// </remarks>
internal static class FurionDiagnoseCodes
{
    /// <summary>
    /// 卸载后疑似泄漏
    /// </summary>
    public const string ResidueLeakSuspected = "diagnose.residue.leak_suspected";

    /// <summary>
    /// 卸载后要重启宿主才释放
    /// </summary>
    public const string ResidueRestartPending = "diagnose.residue.restart_pending";

    /// <summary>
    /// 存在待重启条目
    /// </summary>
    public const string PendingRestart = "diagnose.pending_restart";

    /// <summary>
    /// 插件处于失败状态
    /// </summary>
    public const string PluginFailed = "diagnose.plugin_failed";

    /// <summary>
    /// 插件未启用
    /// </summary>
    public const string PluginNotEnabled = "diagnose.plugin_not_enabled";

    /// <summary>
    /// 激活失败
    /// </summary>
    public const string ActivationFailed = "diagnose.activation_failed";

    /// <summary>
    /// 包未签名
    /// </summary>
    public const string UnsignedPackage = "diagnose.unsigned_package";

    /// <summary>
    /// 管理面不可达
    /// </summary>
    public const string ManagementUnreachable = "diagnose.management_unreachable";

    /// <summary>
    /// 管理面拒绝访问
    /// </summary>
    public const string ManagementUnauthorized = "diagnose.management_unauthorized";

    /// <summary>
    /// 管理面缺少端点
    /// </summary>
    public const string ManagementEndpointMissing = "diagnose.management_endpoint_missing";

    /// <summary>
    /// 没有可附加的托管进程
    /// </summary>
    public const string ProcessNotFound = "diagnose.process_not_found";

    /// <summary>
    /// 转储采集失败
    /// </summary>
    public const string DumpCollectFailed = "diagnose.dump_collect_failed";

    /// <summary>
    /// 转储分析失败
    /// </summary>
    public const string DumpAnalyzeFailed = "diagnose.dump_analyze_failed";

    /// <summary>
    /// 转储文件不存在
    /// </summary>
    public const string DumpNotFound = "diagnose.dump_not_found";

    /// <summary>
    /// 转储里没有托管运行时
    /// </summary>
    public const string NoRuntime = "diagnose.no_runtime";

    /// <summary>
    /// 证据不足，无法下结论
    /// </summary>
    public const string Inconclusive = "diagnose.inconclusive";
}
