// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Mvc;
using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.ComponentModel;
using System.Diagnostics;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 健康查询控制器
/// </summary>
/// <remarks>
/// 控制器只写根视角路由，公开地址由大脑按挂载槽加前缀。
/// 全部动作用权限短码 <c>health.view</c>，完整权限码按插件标识拼接。
/// 插件健康取管理面实时报告，检查项含大脑内置检查与插件自检。
/// </remarks>
/// <param name="administration">插件健康与残留查询面</param>
/// <param name="healthChecks">健康检查服务</param>
[FurionController]
[Route("health")]
[FurionPermission(FurionSandboxPermissions.ViewHealth, "View health")]
public sealed class HealthController(IFurionPluginRuntimeObservationAdministration administration, HealthCheckService healthChecks)
{
    /// <summary>
    /// 宿主实例标识，进程重启后变化
    /// </summary>
    private static readonly string s_instanceId = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 宿主进程启动时间，UTC 时间
    /// </summary>
    private static readonly DateTimeOffset s_startedAtUtc = ResolveStartedAtUtc();

    /// <summary>
    /// 读取宿主健康
    /// </summary>
    /// <remarks>
    /// 执行原生健康检查体系注册的全部检查项。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>宿主健康行</returns>
    [HttpGet]
    public async Task<IActionResult> Host(CancellationToken cancellationToken)
    {
        var report = await healthChecks.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        var checks = report.Entries
            .OrderBy(static entry => entry.Key, StringComparer.Ordinal)
            .Select(static entry => new FurionSandboxHostHealthCheckRow(
                entry.Key,
                StatusText(entry.Value.Status),
                entry.Value.Duration.TotalMilliseconds,
                entry.Value.Description))
            .ToArray();
        return new OkObjectResult(new FurionSandboxHostHealthRow(s_instanceId, s_startedAtUtc, StatusText(report.Status), report.TotalDuration.TotalMilliseconds, checks));
    }

    /// <summary>
    /// 读取运行面插件健康
    /// </summary>
    /// <remarks>
    /// 实时评估全部运行插件。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件健康列表响应</returns>
    [HttpGet("plugins")]
    public async Task<IActionResult> Plugins(CancellationToken cancellationToken)
    {
        var reports = await administration.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        var rows = reports
            .OrderBy(static report => report.PluginId, StringComparer.Ordinal)
            .Select(static report => new FurionSandboxPluginHealthRow(
                report.PluginId,
                StatusText(report.Report.Status),
                report.CheckedAtUtc,
                report.Report.Entries
                    .OrderBy(static entry => entry.Key, StringComparer.Ordinal)
                    .Select(static entry => new FurionSandboxPluginHealthCheckRow(
                        entry.Key,
                        StatusText(entry.Value.Status),
                        entry.Value.Description,
                        entry.Value.Duration.TotalMilliseconds,
                        entry.Value.Tags.Contains(FurionPluginHealthReport.KernelTag))
                    {
                        Skipped = entry.Value.Data?.TryGetValue("skipped", out var skipped) == true && skipped is true
                    })
                    .ToArray()))
            .ToArray();
        return new OkObjectResult(new FurionSandboxPluginHealthListRow(rows));
    }

    /// <summary>
    /// 读取宿主进程启动时间
    /// </summary>
    /// <returns>启动时间，读取失败时取当前 UTC 时间</returns>
    private static DateTimeOffset ResolveStartedAtUtc()
    {
        try
        {
            return new DateTimeOffset(Process.GetCurrentProcess().StartTime.ToUniversalTime(), TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or Win32Exception)
        {
            return DateTimeOffset.UtcNow;
        }
    }

    /// <summary>
    /// 取健康状态的小写标识
    /// </summary>
    /// <param name="status">健康状态</param>
    /// <returns>小写状态标识</returns>
    private static string StatusText(HealthStatus status) => status.ToString().ToLowerInvariant();
}
