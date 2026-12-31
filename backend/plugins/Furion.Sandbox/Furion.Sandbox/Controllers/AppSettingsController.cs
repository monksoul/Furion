// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Sandbox.Settings;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 应用工作区设置读写控制器
/// </summary>
/// <remarks>
/// 设置只影响控制台呈现，写入后左侧菜单与置顶区立即按新值渲染。
/// 插件卸载时由存储自行摘掉对应条目。
/// </remarks>
/// <param name="settings">应用设置存储</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="loggerFactory">日志工厂，默认空时不写管理审计</param>
[FurionController]
[FurionSandboxAudit]
[Route("apps/settings")]
[FurionPermission(FurionSandboxPermissions.ViewPlugins, "View plugins")]
public sealed class AppSettingsController(FurionSandboxAppSettingsStore settings, IHttpContextAccessor httpContextAccessor, ILoggerFactory? loggerFactory = null)
{
    /// <summary>
    /// 管理审计日志
    /// </summary>
    private readonly ILogger? _audit = loggerFactory?.CreateLogger("Furion.Sandbox.Administration.Audit");

    /// <summary>
    /// 当前操作者名称
    /// </summary>
    private string? OperatorName => httpContextAccessor.HttpContext?.User?.Identity?.Name;

    /// <summary>
    /// 读取应用设置
    /// </summary>
    /// <returns>应用设置</returns>
    [HttpGet]
    public IActionResult Read() => new OkObjectResult(settings.Read());

    /// <summary>
    /// 整体保存应用设置
    /// </summary>
    /// <remarks>
    /// 置顶、分组、未归组与别名非法或数量超限返回 400。
    /// 设置文件不可写返回 503。
    /// </remarks>
    /// <param name="request">写入请求体</param>
    /// <returns>规范化后实际生效的设置</returns>
    [HttpPut]
    [FurionPermission(FurionSandboxPermissions.ManageSettings, "Manage settings")]
    public IActionResult Write([FromBody] FurionSandboxAppSettingsWriteRequest request)
    {
        try
        {
            var saved = settings.Save(new FurionSandboxAppSettings(
                request.PinnedPluginIds ?? [],
                request.Groups ?? [],
                request.UngroupedPluginIds ?? [],
                request.Aliases ?? new Dictionary<string, string>(StringComparer.Ordinal)));
            _audit?.LogInformation(
                "Application settings administration {Action} by operator {Operator} with {GroupCount} group(s) and {PinnedCount} pinned plugin(s).",
                "write",
                FurionSandboxAuditStore.SanitizeText(OperatorName ?? "unknown"),
                saved.Groups.Count,
                saved.PinnedPluginIds.Count);
            return new OkObjectResult(saved);
        }
        catch (ArgumentException exception)
        {
            var field = exception.ParamName switch
            {
                nameof(FurionSandboxAppSettings.PinnedPluginIds) => nameof(FurionSandboxAppSettings.PinnedPluginIds),
                nameof(FurionSandboxAppSettings.UngroupedPluginIds) => nameof(FurionSandboxAppSettings.UngroupedPluginIds),
                nameof(FurionSandboxAppSettings.Aliases) => nameof(FurionSandboxAppSettings.Aliases),
                _ => nameof(FurionSandboxAppSettings.Groups)
            };
            return new BadRequestObjectResult(new ValidationProblemDetails(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [field] = [exception.Message]
            })
            {
                Status = StatusCodes.Status400BadRequest
            });
        }
        catch (InvalidOperationException exception)
        {
            return new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "The application settings could not be saved.",
                Detail = exception.Message
            })
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable
            };
        }
    }
}
