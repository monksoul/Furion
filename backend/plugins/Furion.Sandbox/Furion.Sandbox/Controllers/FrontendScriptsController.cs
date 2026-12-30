// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;
using Furion.Mvc;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 前端脚本注入配置读写控制器
/// </summary>
/// <remarks>
/// 读写运行时配置节 <c>Furion:Frontend:Scripts</c>。
/// 保存后下一次打开插件前端页面即按新脚本注入。
/// </remarks>
/// <param name="administration">前端脚本注入管理面</param>
/// <param name="configurations">全局配置管理面</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="loggerFactory">日志工厂，默认空时不写管理审计</param>
[FurionController]
[FurionSandboxAudit]
[Route("frontend/scripts")]
[FurionPermission(FurionSandboxPermissions.ViewSettings, "View settings")]
public sealed class FrontendScriptsController(IFurionFrontendScriptAdministration administration, IFurionConfigurationAdministration configurations, IHttpContextAccessor httpContextAccessor, ILoggerFactory? loggerFactory = null)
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
    /// 读取运行时配置里的前端脚本清单
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>脚本清单与配置存储形态</returns>
    [HttpGet]
    public async Task<IActionResult> Read(CancellationToken cancellationToken)
    {
        var current = await administration.ReadAsync(cancellationToken).ConfigureAwait(false);
        var rows = current
            .Select(static script => new FurionSandboxFrontendScriptRow(
                script.TargetPluginId,
                script.Placement is FurionFrontendScriptPlacement.Body ? "body" : "head",
                script.Content,
                script.Title))
            .ToArray();
        var storage = configurations.Persistence is FurionConfigurationPersistence.Memory ? "memory" : "file";
        return new OkObjectResult(new FurionSandboxFrontendScriptsResult(rows, storage));
    }

    /// <summary>
    /// 整体替换前端脚本配置
    /// </summary>
    /// <remarks>
    /// 写入面不可用时返回 503。
    /// </remarks>
    /// <param name="request">写入请求体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入结果，含是否改动与改动键数</returns>
    /// <exception cref="FurionConfigurationException">请求体为空、请求体缺失或脚本取值非法时抛出</exception>
    [HttpPut]
    [FurionPermission(FurionSandboxPermissions.ManageSettings, "Manage settings")]
    public async Task<IActionResult> Write([FromBody] FurionSandboxFrontendScriptsWriteRequest request, CancellationToken cancellationToken)
    {
        if (!administration.IsAvailable)
        {
            return new ObjectResult(new FurionSandboxFrontendScriptsWriteResult(false, 0))
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable
            };
        }

        if (request is null || request.Items is null)
        {
            throw FurionConfigurationException.InvalidRequest("A frontend scripts write body with an 'items' array is required.");
        }

        var items = new List<FurionFrontendScript>(request.Items.Count);
        foreach (var item in request.Items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Content))
            {
                throw FurionConfigurationException.InvalidRequest("Every frontend script item must have non-empty content.");
            }

            var placement = ParsePlacement(item.Placement);
            items.Add(new FurionFrontendScript(item.Content, placement, item.TargetPluginId, item.Title));
        }

        var changedKeys = await administration.ReplaceAsync(items, cancellationToken).ConfigureAwait(false);
        _audit?.LogInformation(
            "Frontend scripts administration {Action} by operator {Operator} with {Count} item(s) and outcome {Outcome}.",
            "write",
            FurionSandboxAuditStore.SanitizeText(OperatorName ?? "unknown"),
            items.Count,
            changedKeys > 0 ? "changed" : "unchanged");
        return new OkObjectResult(new FurionSandboxFrontendScriptsWriteResult(changedKeys > 0, changedKeys));
    }

    /// <summary>
    /// 把插入位置文本解析为枚举
    /// </summary>
    /// <param name="text">插入位置文本，空表示 head</param>
    /// <returns>插入位置</returns>
    /// <exception cref="FurionConfigurationException">文本不是 head 或 body 时抛出</exception>
    private static FurionFrontendScriptPlacement ParsePlacement(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return FurionFrontendScriptPlacement.Head;
        }

        return text.Trim().ToLowerInvariant() switch
        {
            "head" => FurionFrontendScriptPlacement.Head,
            "body" => FurionFrontendScriptPlacement.Body,
            _ => throw FurionConfigurationException.InvalidRequest("Frontend script placement must be 'head' or 'body'.")
        };
    }
}
