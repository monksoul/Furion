// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 事件记录行
/// </summary>
/// <param name="TimestampUtc">发生时刻</param>
/// <param name="PluginId">发布者插件标识，大脑自身事件为 <c>furion</c></param>
/// <param name="TargetPluginId">事件指向的插件标识，生命周期事件为被操作的插件，无目标时为空</param>
/// <param name="EventType">事件类型全名</param>
/// <param name="Level">事件级别小写标识</param>
/// <param name="Message">可读描述</param>
/// <param name="Data">序列化的事件负载 JSON，无负载时为空</param>
public sealed record FurionSandboxEventRow(DateTimeOffset TimestampUtc, string? PluginId, string? TargetPluginId, string EventType, string Level, string Message, string? Data);

/// <summary>
/// 事件分页响应
/// </summary>
/// <remarks>
/// 按时间倒序分页返回。
/// 采集关闭时新事件不再写入缓冲，已有记录仍可查询。
/// </remarks>
/// <param name="Items">当前页事件行</param>
/// <param name="Total">过滤后总条数</param>
/// <param name="Page">当前页码</param>
/// <param name="PageSize">每页条数</param>
/// <param name="Plugins">归属插件过滤选项，取运行面插件与大脑的标识</param>
/// <param name="CaptureEnabled">当前是否采集新事件</param>
public sealed record FurionSandboxEventListRow(IReadOnlyList<FurionSandboxEventRow> Items, int Total, int Page, int PageSize, IReadOnlyList<string> Plugins, bool CaptureEnabled);

/// <summary>
/// 缓冲日志行
/// </summary>
/// <param name="TimestampUtc">发生时刻</param>
/// <param name="Level">日志级别小写标识</param>
/// <param name="Category">来源分类</param>
/// <param name="Message">日志消息</param>
/// <param name="Exception">完整异常文本，已脱敏且受缓冲上限约束，无异常时为空</param>
public sealed record FurionSandboxLogRow(DateTimeOffset TimestampUtc, string Level, string Category, string Message, string? Exception);

/// <summary>
/// 缓冲日志分页响应
/// </summary>
/// <remarks>
/// 按时间倒序分页返回。
/// </remarks>
/// <param name="Items">当前页日志行</param>
/// <param name="Total">过滤后总条数</param>
/// <param name="Page">当前页码</param>
/// <param name="PageSize">每页条数</param>
public sealed record FurionSandboxLogListRow(IReadOnlyList<FurionSandboxLogRow> Items, int Total, int Page, int PageSize);

/// <summary>
/// 事件投递指标
/// </summary>
/// <remarks>
/// 只出现在响应中，不参与请求绑定。
/// </remarks>
/// <param name="Published">已发布事件数</param>
/// <param name="Delivered">成功投递数</param>
/// <param name="Failed">投递失败数</param>
/// <param name="Canceled">投递取消数</param>
/// <param name="Handlers">订阅处理器数</param>
/// <param name="Partitions">占用中的有序分区数</param>
public sealed record FurionSandboxEventDeliveryRow(long Published, long Delivered, long Failed, long Canceled, int Handlers, int Partitions);

/// <summary>
/// 缓冲占用指标
/// </summary>
/// <remarks>
/// 取查询时刻的条数。
/// </remarks>
/// <param name="Events">事件缓冲当前条数</param>
/// <param name="Logs">日志缓冲当前条数</param>
public sealed record FurionSandboxBufferRow(int Events, int Logs);

/// <summary>
/// 看门狗指标
/// </summary>
/// <remarks>
/// 看门狗给一次调用设上限，超时后取消调用。
/// </remarks>
/// <param name="Timeouts">保留的超时记录数</param>
/// <param name="ActiveGuards">执行中守卫数</param>
public sealed record FurionSandboxWatchdogRow(int Timeouts, int ActiveGuards);

/// <summary>
/// 看门狗超时明细行
/// </summary>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Phase">阶段名</param>
/// <param name="TimeoutMs">本次生效的限时毫秒数</param>
/// <param name="ElapsedMs">实际耗时毫秒数</param>
/// <param name="Disposition">超时处置方式小写标识</param>
/// <param name="ResourcesReleased">资源是否已回收</param>
/// <param name="TimestampUtc">记录时间</param>
public sealed record FurionSandboxWatchdogTimeoutRow(string PluginId, string Phase, double TimeoutMs, double ElapsedMs, string Disposition, bool ResourcesReleased, DateTimeOffset TimestampUtc);

/// <summary>
/// 看门狗执行中守卫行
/// </summary>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Phase">阶段名</param>
/// <param name="Scope">归因范围</param>
/// <param name="StartedAtUtc">开始时间</param>
/// <param name="DeadlineUtc">截止时间</param>
public sealed record FurionSandboxWatchdogGuardRow(string PluginId, string Phase, string Scope, DateTimeOffset StartedAtUtc, DateTimeOffset DeadlineUtc);

/// <summary>
/// 看门狗明细响应
/// </summary>
/// <param name="Timeouts">超时明细</param>
/// <param name="Guards">执行中守卫明细</param>
public sealed record FurionSandboxWatchdogDetailRow(IReadOnlyList<FurionSandboxWatchdogTimeoutRow> Timeouts, IReadOnlyList<FurionSandboxWatchdogGuardRow> Guards);

/// <summary>
/// 关键指标响应
/// </summary>
/// <remarks>
/// 只出现在响应中，不参与请求绑定。
/// </remarks>
/// <param name="EventDelivery">事件投递指标</param>
/// <param name="Buffers">缓冲占用指标</param>
/// <param name="Watchdog">看门狗指标</param>
public sealed record FurionSandboxMetricsRow(FurionSandboxEventDeliveryRow EventDelivery, FurionSandboxBufferRow Buffers, FurionSandboxWatchdogRow Watchdog);

/// <summary>
/// 发现记录行
/// </summary>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Family">发现族名</param>
/// <param name="ContractTypeName">契约类型全名，无契约时为空</param>
/// <param name="ImplementationTypeName">实现类型全名</param>
/// <param name="SourceAssembly">来源程序集简单名</param>
/// <param name="DeclarationKind">声明方式小写标识</param>
/// <param name="Status">记录状态小写标识</param>
/// <param name="FailureCode">失败冻结码，成功时为空</param>
/// <param name="TimestampUtc">记录时刻</param>
public sealed record FurionSandboxDiscoveryRecordRow(string PluginId, string Family, string? ContractTypeName, string ImplementationTypeName, string SourceAssembly, string DeclarationKind, string Status, string? FailureCode, DateTimeOffset TimestampUtc);

/// <summary>
/// 发现结果汇总行
/// </summary>
/// <param name="Total">记录总数</param>
/// <param name="Active">生效条数</param>
/// <param name="Superseded">被覆盖条数</param>
/// <param name="Failed">失败条数</param>
/// <param name="GeneratedAtUtc">汇总时刻</param>
public sealed record FurionSandboxDiscoverySummaryRow(int Total, int Active, int Superseded, int Failed, DateTimeOffset GeneratedAtUtc);

/// <summary>
/// 发现观测响应
/// </summary>
/// <param name="Summary">汇总数量</param>
/// <param name="Items">最近发现记录，最多一页</param>
/// <param name="Plugins">可用于过滤的插件标识清单</param>
public sealed record FurionSandboxDiscoveryRow(FurionSandboxDiscoverySummaryRow Summary, IReadOnlyList<FurionSandboxDiscoveryRecordRow> Items, IReadOnlyList<string> Plugins);
