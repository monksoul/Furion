// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;
using Furion.Mvc;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 运行时配置读写控制器
/// </summary>
/// <remarks>
/// 检视全局运行时配置的全部节，机密键值为空。
/// 写入只改运行时配置，内存态存储在重启后丢失。
/// </remarks>
/// <param name="settings">全局运行时配置管理面</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="loggerFactory">日志工厂，默认空时不写管理审计</param>
[FurionController]
[FurionSandboxAudit]
[Route("settings")]
[FurionPermission(FurionSandboxPermissions.ViewSettings, "View settings")]
public sealed class SettingsController(IFurionConfigurationAdministration settings, IHttpContextAccessor httpContextAccessor, ILoggerFactory? loggerFactory = null)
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
    /// 内存态存储标识
    /// </summary>
    private const string StorageMemory = "memory";

    /// <summary>
    /// 文件持久化存储标识
    /// </summary>
    private const string StorageFile = "file";

    /// <summary>
    /// 分层列出运行时配置
    /// </summary>
    /// <param name="section">节路径，传空表示全部配置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分层配置项清单，机密键值为空</returns>
    /// <exception cref="FurionConfigurationException">节路径格式非法时抛出</exception>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? section, CancellationToken cancellationToken)
    {
        var entries = await settings.InspectAsync(section, cancellationToken).ConfigureAwait(false);
        var rows = entries
            .Select(static entry => new FurionSandboxSettingsEntry(entry.Key, entry.Value, entry.Provider, entry.IsSecret, entry.IsOverridden, entry.Origin)
            {
                IsConfigured = entry.IsConfigured
            })
            .ToArray();
        var storage = settings.Persistence is FurionConfigurationPersistence.Memory ? StorageMemory : StorageFile;
        return new OkObjectResult(new FurionSandboxSettingsResult(rows, storage));
    }

    /// <summary>
    /// 写入运行时配置项
    /// </summary>
    /// <remarks>
    /// 运行时配置写入面不可用时返回 503。
    /// </remarks>
    /// <param name="key">配置键全路径</param>
    /// <param name="body">写入请求体，<c>value</c> 为 JSON null 时移除这个键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入结果，含是否改动与重启后能否保留</returns>
    /// <exception cref="FurionConfigurationException">请求体非法、配置键格式非法或受保护时抛出</exception>
    [HttpPut("{key}")]
    [FurionPermission(FurionSandboxPermissions.ManageSettings, "Manage settings")]
    public async Task<IActionResult> Write(string key, [FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        if (!settings.IsAvailable)
        {
            return new ObjectResult(new FurionSandboxSettingsWriteResult(key, false, "The runtime configuration writer is not available; the change was not applied."))
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable
            };
        }

        if (body.ValueKind is not JsonValueKind.Object || !body.TryGetProperty("value", out var valueElement))
        {
            throw FurionConfigurationException.InvalidRequest("A configuration write body with a 'value' property is required.");
        }

        var value = valueElement.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => valueElement.GetString(),
            _ => throw FurionConfigurationException.InvalidRequest("The configuration 'value' must be a string or null.")
        };
        var isSecret = body.TryGetProperty("isSecret", out var secretElement)
            && secretElement.ValueKind is JsonValueKind.True;
        var changed = await settings.SetAsync(key, value, isSecret, cancellationToken).ConfigureAwait(false);
        _audit?.LogInformation(
            "Settings administration {Action} on {Key} by operator {Operator} with outcome {Outcome}.",
            value is null ? "remove" : "write",
            key,
            OperatorName ?? "unknown",
            changed ? "changed" : "unchanged");
        var note = settings.Persistence is FurionConfigurationPersistence.Memory
            ? "The change is stored in memory only and will be lost when the host restarts."
            : "The change is persisted to the file-backed configuration store and will survive a host restart.";
        return new OkObjectResult(new FurionSandboxSettingsWriteResult(key, changed, note));
    }
}
