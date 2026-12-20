// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;
using Furion.Mvc;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件配置节的 JSON 文档读写控制器
/// </summary>
/// <remarks>
/// 读写范围固定是 <c>Furion:Plugins:{插件标识}</c>。
/// 只有进程内插件有配置节，进程型与纯前端插件读写都返回 409。
/// 机密键的值一律为空，写回时原样保留。
/// </remarks>
/// <param name="administration">插件管理面</param>
/// <param name="configurations">插件配置节的 JSON 文档管理面</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="loggerFactory">日志工厂，默认空时不写管理审计</param>
[FurionController]
[FurionSandboxAudit]
[Route("plugins/{id}/configuration")]
[FurionPermission(FurionSandboxPermissions.ViewSettings, "View settings")]
public sealed class PluginConfigurationController(IFurionPluginAdministration administration, IFurionPluginConfigurationAdministration configurations, IHttpContextAccessor httpContextAccessor, ILoggerFactory? loggerFactory = null)
{
    /// <summary>
    /// 管理审计日志
    /// </summary>
    private readonly ILogger? _audit = loggerFactory?.CreateLogger("Furion.Sandbox.Administration.Audit");

    /// <summary>
    /// 内存态存储标识
    /// </summary>
    private const string StorageMemory = "memory";

    /// <summary>
    /// 文件持久化存储标识
    /// </summary>
    private const string StorageFile = "file";

    /// <summary>
    /// 当前操作者名称
    /// </summary>
    private string? OperatorName => httpContextAccessor.HttpContext?.User?.Identity?.Name;

    /// <summary>
    /// 读取插件配置节的 JSON 文档
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件配置节文档，没有这个插件为 404，不是进程内插件为 409</returns>
    [HttpGet]
    public async Task<IActionResult> Read(string id, CancellationToken cancellationToken)
    {
        var record = administration.Find(id);
        if (record is null)
        {
            return new NotFoundResult();
        }

        if (record.Manifest.Shape is not FurionPluginShape.InProcess)
        {
            return NotInProcess(id);
        }

        var document = await configurations.ReadAsync(id, cancellationToken).ConfigureAwait(false);
        var storage = configurations.Persistence is FurionConfigurationPersistence.Memory ? StorageMemory : StorageFile;
        return new OkObjectResult(new FurionSandboxPluginConfigurationResult(document.PluginId, document.Json, document.SecretKeys, storage));
    }

    /// <summary>
    /// 用一份 JSON 对象整体替换插件配置节
    /// </summary>
    /// <remarks>
    /// 运行时配置写入面不可用时返回 503。
    /// 文档超长返回 413。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <param name="body">写入请求体，<c>json</c> 是配置节的 JSON 对象文本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入结果，含是否改动与重启后能否保留</returns>
    /// <exception cref="FurionConfigurationException">请求体非法、文档不是合法 JSON 对象、键非法或命中受保护键时抛出</exception>
    [HttpPut]
    [FurionPermission(FurionSandboxPermissions.ManageSettings, "Manage settings")]
    public async Task<IActionResult> Write(string id, [FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        var record = administration.Find(id);
        if (record is null)
        {
            return new NotFoundResult();
        }

        if (record.Manifest.Shape is not FurionPluginShape.InProcess)
        {
            return NotInProcess(id);
        }

        if (!configurations.IsAvailable)
        {
            return new ObjectResult(new FurionSandboxPluginConfigurationWriteResult(id, false))
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable
            };
        }

        if (body.ValueKind is not JsonValueKind.Object || !body.TryGetProperty("json", out var jsonElement) ||
            jsonElement.ValueKind is not JsonValueKind.String || jsonElement.GetString() is not { } json)
        {
            throw FurionConfigurationException.InvalidRequest("A plugin configuration write body with a string 'json' property is required.");
        }

        if (json.Length > FurionDefaults.MaxPluginConfigurationDocumentLength)
        {
            return new ContentResult
            {
                StatusCode = StatusCodes.Status413PayloadTooLarge,
                Content = $"The plugin configuration document exceeds the limit of {FurionDefaults.MaxPluginConfigurationDocumentLength} characters."
            };
        }

        var changedKeys = await configurations.WriteAsync(id, json, cancellationToken).ConfigureAwait(false);
        _audit?.LogInformation(
            "Plugin configuration administration {Action} on {PluginId} by operator {Operator} with outcome {Outcome}.",
            "write",
            FurionSandboxAuditStore.SanitizeText(id),
            FurionSandboxAuditStore.SanitizeText(OperatorName ?? "unknown"),
            changedKeys > 0 ? "changed" : "unchanged");
        return new OkObjectResult(new FurionSandboxPluginConfigurationWriteResult(id, changedKeys > 0));
    }

    /// <summary>
    /// 构造插件不是进程内插件的拒绝响应
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <returns>409 响应</returns>
    private static ObjectResult NotInProcess(string id) => new(new ProblemDetails
    {
        Status = StatusCodes.Status409Conflict,
        Title = "The plugin has no host-side configuration section.",
        Detail = $"Plugin '{FurionSandboxAuditStore.SanitizeText(id)}' is not an in-process plugin; only in-process plugins read Furion:Plugins:{{pluginId}}."
    })
    {
        StatusCode = StatusCodes.Status409Conflict
    };
}
