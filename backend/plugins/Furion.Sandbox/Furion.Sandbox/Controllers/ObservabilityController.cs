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
using System.Text.RegularExpressions;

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
    /// 日志级别全部枚举值
    /// </summary>
    private static readonly LogLevel[] s_levels = [.. Enum.GetValues<LogLevel>()];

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
        var result = eventBuffer.Query(pluginId, eventType, ParseLevel(level), page, PageSize);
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
        var result = logBuffer.Query(ParseLevel(level), null, search, page, PageSize);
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
        var plugins = pluginQuery.Running
            .Select(static record => record.PluginId)
            .Append(FurionDefaults.BrainId)
            .Concat(items.Select(static item => item.PluginId))
            .Where(static pluginId => !string.IsNullOrWhiteSpace(pluginId))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static pluginId => pluginId, StringComparer.Ordinal)
            .ToArray();
        return new OkObjectResult(new FurionSandboxDiscoveryRow(
            new FurionSandboxDiscoverySummaryRow(summary.Total, summary.Active, summary.Superseded, summary.Failed, summary.GeneratedAtUtc),
            items,
            plugins));
    }

    /// <summary>
    /// 读取看门狗明细
    /// </summary>
    /// <remarks>
    /// 返回超时记录与执行中守卫，可按插件过滤。
    /// </remarks>
    /// <param name="pluginId">归属插件标识过滤，空不过滤</param>
    /// <param name="limit">单类最多返回条数，默认 100，范围 1 到 200</param>
    /// <returns>看门狗明细响应</returns>
    [HttpGet("watchdog")]
    public IActionResult WatchdogDetail([FromQuery] string? pluginId, [FromQuery] int limit = 100)
    {
        var take = Math.Clamp(limit, 1, 200);
        var timeouts = watchdog.QueryTimeouts(new FurionWatchdogTimeoutQuery(pluginId: pluginId, limit: take))
            .Select(static record => new FurionSandboxWatchdogTimeoutRow(
                record.PluginId,
                record.Phase,
                record.Timeout.TotalMilliseconds,
                record.Elapsed.TotalMilliseconds,
                record.Disposition.ToString().ToLowerInvariant(),
                record.ResourcesReleased,
                record.TimestampUtc))
            .ToArray();
        var guards = watchdog.GetGuards(pluginId)
            .OrderByDescending(static record => record.StartedAtUtc)
            .Take(take)
            .Select(static record => new FurionSandboxWatchdogGuardRow(
                record.PluginId,
                record.Phase,
                record.Scope,
                record.StartedAtUtc,
                record.DeadlineUtc))
            .ToArray();
        return new OkObjectResult(new FurionSandboxWatchdogDetailRow(timeouts, guards));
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
        var timeouts = watchdog.CountTimeouts();
        var guards = watchdog.GetGuards(null).Count;
        return new OkObjectResult(new FurionSandboxMetricsRow(
            new FurionSandboxEventDeliveryRow(statistics.Published, statistics.Delivered, statistics.Failed, statistics.Canceled, statistics.Handlers, statistics.Partitions),
            new FurionSandboxBufferRow(eventBuffer.Count, logBuffer.Count),
            new FurionSandboxWatchdogRow(timeouts, guards)));
    }

    /// <summary>
    /// 从缓冲异常文本中脱敏敏感键值
    /// </summary>
    /// <remarks>
    /// 返回完整异常文本，长度受宿主缓冲上限约束。
    /// </remarks>
    /// <param name="exception">异常文本，无异常时为空</param>
    /// <returns>脱敏后的完整异常文本，无异常时为空</returns>
    /// <exception cref="RegexMatchTimeoutException">脱敏正则超时时抛出</exception>
    internal static string? RedactException(string? exception)
    {
        if (string.IsNullOrWhiteSpace(exception))
        {
            return null;
        }

        return FurionSandboxRedaction.Redact(exception);
    }

    /// <summary>
    /// 解析事件或日志的级别过滤
    /// </summary>
    /// <param name="level">级别文本</param>
    /// <returns>命中的级别，空白或非法时为空</returns>
    private static LogLevel? ParseLevel(string? level)
    {
        if (string.IsNullOrWhiteSpace(level))
        {
            return null;
        }

        var trimmed = level.Trim();
        foreach (var value in s_levels)
        {
            if (string.Equals(value.ToString(), trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }
}
