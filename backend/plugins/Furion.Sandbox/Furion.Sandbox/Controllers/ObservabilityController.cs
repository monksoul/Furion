// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnostics;
using Furion.Discovery;
using Furion.Events;
using Furion.Mvc;
using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Watchdog;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 事件与可观测查询控制器
/// </summary>
/// <remarks>
/// 全部动作需要权限码 <c>observability.view</c>。
/// 事件与日志缓冲只读，级别过滤取值非法时按不过滤处理。
/// </remarks>
/// <param name="eventBuffer">最近事件的只读缓冲</param>
/// <param name="logBuffer">最近日志的只读缓冲</param>
/// <param name="eventBus">进程内事件总线</param>
/// <param name="watchdog">看门狗观测存储</param>
/// <param name="pluginQuery">插件只读查询面</param>
/// <param name="discovery">发现记录存储</param>
[FurionController]
[Route("observability")]
[FurionPermission(FurionSandboxPermissions.ViewObservability, "View observability")]
public sealed class ObservabilityController(
    IFurionEventBuffer eventBuffer,
    IFurionLogBuffer logBuffer,
    IFurionEventBus eventBus,
    IFurionWatchdogMonitorStore watchdog,
    IFurionPluginQuery pluginQuery,
    IFurionDiscoveryStore discovery)
{
    /// <summary>
    /// 单页条数
    /// </summary>
    private const int PageSize = 20;

    /// <summary>
    /// 查询最近事件
    /// </summary>
    /// <remarks>
    /// 按归属插件、事件类型与级别过滤，按时间倒序分页返回最近事件。
    /// 响应带当前事件采集开关。
    /// </remarks>
    /// <param name="pluginId">归属插件标识过滤，空不过滤</param>
    /// <param name="eventType">事件类型全名过滤，空不过滤</param>
    /// <param name="level">事件级别过滤，空不过滤</param>
    /// <param name="page">页码，从 1 起，默认 1</param>
    /// <returns>事件分页响应</returns>
    [HttpGet("events")]
    public IActionResult Events([FromQuery] string? pluginId, [FromQuery] string? eventType, [FromQuery] string? level, [FromQuery] int page = 1)
    {
        var result = eventBuffer.Query(pluginId, eventType, ParseEventLevel(level), page, PageSize);
        var items = result.Items
            .Select(static item => new FurionSandboxEventRow(
                item.TimestampUtc,
                item.PluginId,
                item.TargetPluginId,
                item.EventType,
                item.Level.ToString().ToLowerInvariant(),
                FurionSandboxRedaction.Redact(item.Message)!,
                FurionSandboxRedaction.Redact(item.Payload)))
            .ToArray();
        var plugins = pluginQuery.Running
            .Select(static record => record.PluginId)
            .Append(FurionDefaults.BrainId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static id => id, StringComparer.Ordinal)
            .ToArray();
        return new OkObjectResult(new FurionSandboxEventListRow(items, result.Total, Math.Max(1, page), PageSize, plugins,
            eventBuffer.CaptureEnabled));
    }

    /// <summary>
    /// 查询缓冲日志
    /// </summary>
    /// <remarks>
    /// 按级别过滤，并在消息与异常文本里搜索，按时间倒序分页返回。
    /// </remarks>
    /// <param name="level">日志级别过滤，空不过滤</param>
    /// <param name="search">搜索文本，在消息与异常文本里匹配，空不过滤</param>
    /// <param name="page">页码，从 1 起，默认 1</param>
    /// <returns>缓冲日志分页响应</returns>
    [HttpGet("logs")]
    public IActionResult Logs([FromQuery] string? level, [FromQuery] string? search, [FromQuery] int page = 1)
    {
        var result = logBuffer.Query(ParseLogLevel(level), null, search, page, PageSize);
        var items = result.Items
            .Select(static item => new FurionSandboxLogRow(
                item.TimestampUtc,
                item.Level.ToString().ToLowerInvariant(),
                item.Category,
                FurionSandboxRedaction.Redact(item.Message)!,
                RedactException(item.ExceptionText)))
            .ToArray();
        return new OkObjectResult(new FurionSandboxLogListRow(items, result.Total, Math.Max(1, page), PageSize));
    }

    /// <summary>
    /// 读取发现观测
    /// </summary>
    /// <remarks>
    /// 返回汇总数量与最近一页发现记录，按插件过滤。
    /// </remarks>
    /// <param name="pluginId">归属插件标识过滤，空不过滤</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>发现观测响应</returns>
    [HttpGet("discovery")]
    public async Task<IActionResult> Discovery([FromQuery] string? pluginId, CancellationToken cancellationToken)
    {
        var summary = await discovery.SummarizeAsync(pluginId, cancellationToken).ConfigureAwait(false);
        var items = (await discovery.QueryAsync(new FurionDiscoveryQuery(pluginId: pluginId, limit: PageSize), cancellationToken).ConfigureAwait(false))
            .Select(static record => new FurionSandboxDiscoveryRecordRow(
                record.PluginId,
                record.Family,
                record.ContractTypeName,
                record.ImplementationTypeName,
                record.SourceAssembly,
                record.DeclarationKind.ToString().ToLowerInvariant(),
                record.Status.ToString().ToLowerInvariant(),
                record.FailureCode,
                record.TimestampUtc))
            .ToArray();
        return new OkObjectResult(new FurionSandboxDiscoveryRow(
            new FurionSandboxDiscoverySummaryRow(summary.Total, summary.Active, summary.Superseded, summary.Failed, summary.GeneratedAtUtc),
            items));
    }

    /// <summary>
    /// 读取关键指标
    /// </summary>
    /// <remarks>
    /// 返回事件投递统计、两个缓冲的当前条数与看门狗的超时记录、执行中守卫数。
    /// </remarks>
    /// <returns>关键指标响应</returns>
    [HttpGet("metrics")]
    public IActionResult Metrics()
    {
        var statistics = eventBus.GetDeliveryStatistics();
        var timeouts = watchdog.QueryTimeouts(new FurionWatchdogTimeoutQuery()).Count;
        var guards = watchdog.GetGuards(null).Count;
        return new OkObjectResult(new FurionSandboxMetricsRow(
            new FurionSandboxEventDeliveryRow(statistics.Published, statistics.Delivered, statistics.Failed, statistics.Canceled, statistics.Handlers, statistics.Partitions),
            new FurionSandboxBufferRow(eventBuffer.Count, logBuffer.Count),
            new FurionSandboxWatchdogRow(timeouts, guards)));
    }

    /// <summary>
    /// 把异常文本截成首行摘要
    /// </summary>
    /// <remarks>
    /// 只返回首行并截断到 512 字符。
    /// 完整异常由宿主日志保存。
    /// </remarks>
    /// <param name="exception">异常文本，无异常时为空</param>
    /// <returns>首行摘要，无异常时为空</returns>
    internal static string? RedactException(string? exception)
    {
        if (string.IsNullOrWhiteSpace(exception))
        {
            return null;
        }

        var line = exception.Split('\n', 2)[0].Trim();
        var separator = line.IndexOf(": ", StringComparison.Ordinal);
        if (separator > 0
            && line[..separator].EndsWith("Exception", StringComparison.Ordinal)
            && !line[..separator].Contains(' '))
        {
            line = line[(separator + 2)..];
        }

        return line.Length <= 512 ? line : line[..511] + "…";
    }

    /// <summary>
    /// 解析事件级别过滤
    /// </summary>
    /// <param name="level">事件级别文本</param>
    /// <returns>命中的事件级别，无法解析时为空</returns>
    private static LogLevel? ParseEventLevel(string? level) =>
        Enum.TryParse<LogLevel>(level, ignoreCase: true, out var parsed) ? parsed : null;

    /// <summary>
    /// 解析日志级别过滤
    /// </summary>
    /// <param name="level">日志级别文本</param>
    /// <returns>命中的日志级别，无法解析时为空</returns>
    private static LogLevel? ParseLogLevel(string? level) =>
        Enum.TryParse<LogLevel>(level, ignoreCase: true, out var parsed) ? parsed : null;
}
