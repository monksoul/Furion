// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics.Metrics;

namespace Furion.Diagnostics;

/// <summary>
/// 大脑运行期的指标集合
/// </summary>
/// <remarks>
/// 指标可用 OpenTelemetry、dotnet-counters 或 Prometheus 采集。
/// 高频指标不带插件标识标签，要区分插件请看日志和事件。
/// </remarks>
internal static class FurionMetrics
{
    /// <summary>
    /// 仪表名
    /// </summary>
    public const string MeterName = "Furion";

    /// <summary>
    /// 微内核指标仪表
    /// </summary>
    public static readonly Meter Meter = new(MeterName, typeof(FurionMetrics).Assembly.GetName().Version?.ToString());

    /// <summary>
    /// 运行时插件激活成功次数
    /// </summary>
    public static readonly Counter<int> PluginActivated = Meter.CreateCounter<int>("furion.plugin.activated", "1", "Number of successful runtime plugin activations");

    /// <summary>
    /// 运行时插件激活耗时，单位秒
    /// </summary>
    public static readonly Histogram<double> PluginActivationDuration = Meter.CreateHistogram<double>("furion.plugin.activation.duration", "s", "Runtime plugin activation duration");

    /// <summary>
    /// 运行时插件激活失败次数
    /// </summary>
    public static readonly Counter<int> PluginActivationFailures = Meter.CreateCounter<int>("furion.plugin.activation.failures", "1", "Number of failed runtime plugin activations");

    /// <summary>
    /// 运行时插件停用次数
    /// </summary>
    public static readonly Counter<int> PluginDeactivated = Meter.CreateCounter<int>("furion.plugin.deactivated", "1", "Number of runtime plugin deactivations");

    /// <summary>
    /// 插件安装次数
    /// </summary>
    public static readonly Counter<int> PluginInstalled = Meter.CreateCounter<int>("furion.plugin.installed", "1", "Number of plugin installations");

    /// <summary>
    /// 插件卸载次数
    /// </summary>
    public static readonly Counter<int> PluginUninstalled = Meter.CreateCounter<int>("furion.plugin.uninstalled", "1", "Number of plugin uninstallations");

    /// <summary>
    /// 锚点释放成功次数
    /// </summary>
    public static readonly Counter<int> CacheAnchorSucceeded = Meter.CreateCounter<int>("furion.plugin.cache_anchor.succeeded", "1", "Number of cache anchors evicted successfully");

    /// <summary>
    /// 锚点释放失败次数
    /// </summary>
    public static readonly Counter<int> CacheAnchorFailed = Meter.CreateCounter<int>("furion.plugin.cache_anchor.failed", "1", "Number of cache anchors that failed to evict a plugin");

    /// <summary>
    /// 缓存锚点因规则停用而未执行次数
    /// </summary>
    public static readonly Counter<int> CacheAnchorSkipped = Meter.CreateCounter<int>("furion.plugin.cache_anchor.skipped", "1", "Number of cache anchors skipped because their eviction rule was not applied");

    /// <summary>
    /// 事件发布次数
    /// </summary>
    public static readonly Counter<long> EventPublished = Meter.CreateCounter<long>("furion.event.published", "1", "Number of events published");

    /// <summary>
    /// 事件成功投递次数
    /// </summary>
    public static readonly Counter<long> EventDelivered = Meter.CreateCounter<long>("furion.event.delivered", "1", "Number of events delivered");

    /// <summary>
    /// 事件投递失败次数
    /// </summary>
    public static readonly Counter<long> EventFailed = Meter.CreateCounter<long>("furion.event.failed", "1", "Number of failed event deliveries");

    /// <summary>
    /// 事件投递取消次数
    /// </summary>
    public static readonly Counter<long> EventCanceled = Meter.CreateCounter<long>("furion.event.canceled", "1", "Number of canceled event deliveries");

    /// <summary>
    /// 插件看门狗超时次数
    /// </summary>
    public static readonly Counter<int> WatchdogTimeouts = Meter.CreateCounter<int>("furion.watchdog.timeouts", "1", "Number of plugin watchdog timeouts");

    /// <summary>
    /// 看门狗超时记录被逐出的次数
    /// </summary>
    public static readonly Counter<int> WatchdogTimeoutsEvicted = Meter.CreateCounter<int>("furion.watchdog.timeouts.evicted", "1", "Number of watchdog timeout records evicted by ring or cross-bucket eviction");

    /// <summary>
    /// 事件或日志有界缓冲逐出最旧条目的次数
    /// </summary>
    /// <remarks>
    /// <c>stream</c> 标签区分事件与日志，<c>ring</c> 标签区分普通事件、关键事件、日志环与日志通道。
    /// </remarks>
    public static readonly Counter<long> BufferEvicted = Meter.CreateCounter<long>("furion.buffer.evicted", "1", "Number of oldest entries evicted by bounded event/log buffers and the async log channel");

    /// <summary>
    /// 外部进程插件启动次数
    /// </summary>
    public static readonly Counter<int> ExternalProcessStarted = Meter.CreateCounter<int>("furion.external.process.started", "1", "Number of external process plugin starts");

    /// <summary>
    /// 外部进程插件意外退出次数
    /// </summary>
    public static readonly Counter<int> ExternalProcessCrashed = Meter.CreateCounter<int>("furion.external.process.crashed", "1", "Number of unexpected external process plugin exits");

    /// <summary>
    /// 插件间 HTTP 调用成功次数
    /// </summary>
    public static readonly Counter<long> PluginCallTotal = Meter.CreateCounter<long>("furion.plugin.call.total", "1", "Number of successful inter-plugin HTTP calls");

    /// <summary>
    /// 插件间 HTTP 调用失败次数
    /// </summary>
    public static readonly Counter<long> PluginCallFailed = Meter.CreateCounter<long>("furion.plugin.call.failed", "1", "Number of failed inter-plugin HTTP calls");

    /// <summary>
    /// 插件间 HTTP 调用耗时，单位秒
    /// </summary>
    public static readonly Histogram<double> PluginCallDuration = Meter.CreateHistogram<double>("furion.plugin.call.duration", "s", "Inter-plugin HTTP call duration");

    /// <summary>
    /// 卸载等待窗口后装载上下文仍未回收的插件数
    /// </summary>
    public static readonly Counter<int> PluginUnloadContextLeaked = Meter.CreateCounter<int>("furion.plugin.unload_context_leaked", "1", "Number of plugins whose load context remained alive after the bounded unload window");

    /// <summary>
    /// 按聚合健康状态统计的运行插件数
    /// </summary>
    /// <remarks>
    /// 按健康状态打 <c>status</c> 标签。
    /// </remarks>
    public static readonly UpDownCounter<int> PluginHealth = Meter.CreateUpDownCounter<int>("furion.plugin.health", "1", "Number of running plugins by aggregated health status");

    /// <summary>
    /// 插件能力、归属或跨插件调用被拒绝的次数
    /// </summary>
    /// <remarks>
    /// 只带受控拒绝原因标签，插件归因与目标写安全警告日志。
    /// </remarks>
    public static readonly Counter<int> SecurityDenied = Meter.CreateCounter<int>("furion.security.denied", "1", "Number of denied plugin capability, attribution or interop call attempts");

    /// <summary>
    /// 插件健康检查评估次数
    /// </summary>
    /// <remarks>
    /// 按检查结果打标签。
    /// </remarks>
    public static readonly Counter<int> PluginHealthCheckEvaluations = Meter.CreateCounter<int>("furion.plugin.health_check.evaluations", "1", "Number of plugin health check evaluations by result");

    /// <summary>
    /// 插件健康检查超时次数
    /// </summary>
    public static readonly Counter<int> PluginHealthCheckTimeouts = Meter.CreateCounter<int>("furion.plugin.health_check.timeouts", "1", "Number of plugin health checks that exceeded the timeout");

    /// <summary>
    /// 插件健康变化事件发布失败次数
    /// </summary>
    /// <remarks>
    /// 失败的变更保留旧状态，下次巡检重试。
    /// </remarks>
    public static readonly Counter<int> PluginHealthChangedPublishFailures = Meter.CreateCounter<int>("furion.plugin.health.changed_publish_failures", "1", "Number of failed publications of plugin health changed events");
}
