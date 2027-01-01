// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Security;

/// <summary>
/// 管理写操作审计过滤器
/// </summary>
/// <remarks>
/// 只记非 GET 请求，成功、拒绝与失败都落一条记录，控制器自行记录时跳过。
/// 动作名取控制器与动作，目标依次取路由参数、响应目标与全局资源标识。
/// 审计写失败不影响操作结果。
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class FurionSandboxAuditAttribute : Attribute, IAsyncActionFilter
{
    /// <summary>
    /// 控制器记录本请求审计的标记键
    /// </summary>
    internal const string ControllerAuditOwnedItemKey = "Furion.Sandbox.ControllerAuditOwned";

    /// <summary>
    /// 按控制器与动作名登记的全局资源标识
    /// </summary>
    private static readonly Dictionary<string, string> s_globalTargets = new(StringComparer.Ordinal)
    {
        ["AppSettings.Write"] = "apps/settings",
        ["FrontendScripts.Write"] = "frontend/scripts",
        ["HostMemory.Collect"] = "host/memory"
    };

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">过滤器上下文或后续委托为空时抛出</exception>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (HttpMethods.IsGet(context.HttpContext.Request.Method))
        {
            _ = await next().ConfigureAwait(false);
            return;
        }

        ActionExecutedContext executed;
        try
        {
            executed = await next().ConfigureAwait(false);
        }
        catch
        {
            Record(context, null, FurionSandboxAuditStore.FaultedOutcome, StatusCodes.Status500InternalServerError);
            throw;
        }

        var statusCode = executed.Exception is null ? StatusCodeOf(executed) : StatusCodes.Status500InternalServerError;
        var outcome = executed.Exception is not null
            ? FurionSandboxAuditStore.FaultedOutcome
            : statusCode < StatusCodes.Status400BadRequest
                ? FurionSandboxAuditStore.SucceededOutcome
                : statusCode >= StatusCodes.Status500InternalServerError
                    ? FurionSandboxAuditStore.FaultedOutcome
                    : FurionSandboxAuditStore.DeniedOutcome;
        Record(context, executed, outcome, statusCode);
    }

    /// <summary>
    /// 取执行结果的 HTTP 状态码
    /// </summary>
    /// <param name="executed">动作执行结果</param>
    /// <returns>状态码，没有显式状态码时按 200</returns>
    private static int StatusCodeOf(ActionExecutedContext executed) => executed.Result switch
    {
        ObjectResult { StatusCode: { } statusCode } => statusCode,
        StatusCodeResult result => result.StatusCode,
        _ => StatusCodes.Status200OK
    };

    /// <summary>
    /// 落一条审计记录
    /// </summary>
    /// <param name="context">动作执行上下文</param>
    /// <param name="executed">动作执行结果，异常时为空</param>
    /// <param name="outcome">结果</param>
    /// <param name="statusCode">状态码</param>
    private static void Record(ActionExecutingContext context, ActionExecutedContext? executed, string outcome, int statusCode)
    {
        if (context.HttpContext.Items.ContainsKey(ControllerAuditOwnedItemKey))
        {
            return;
        }

        var store = context.HttpContext.RequestServices.GetService<FurionSandboxAuditStore>();
        if (store is null)
        {
            return;
        }

        var routeValues = context.ActionDescriptor.RouteValues;
        var action = (routeValues.TryGetValue("controller", out var controller) ? controller : "unknown")
            + "."
            + (routeValues.TryGetValue("action", out var name) ? name : "unknown");
        var target = ResolveTarget(context, executed, action);
        var recorded = store.Record(new FurionSandboxAuditEntry(
            DateTimeOffset.UtcNow,
            FurionSandboxAuditStore.SanitizeText(context.HttpContext.User.Identity?.Name ?? "unknown"),
            FurionSandboxAuditStore.SanitizeText(action),
            target is null ? null : FurionSandboxAuditStore.SanitizeText(target),
            outcome,
            statusCode,
            FurionSandboxAuditStore.SanitizeText(context.HttpContext.TraceIdentifier)));
        if (!recorded)
        {
            context.HttpContext.RequestServices.GetService<ILoggerFactory>()?
                .CreateLogger(typeof(FurionSandboxAuditAttribute))
                .LogError("The sandbox management audit for {Action} with {Outcome} could not be persisted; the operation result must be treated as not audited. Trace id: {TraceId}.", action, outcome, context.HttpContext.TraceIdentifier);
        }
    }

    /// <summary>
    /// 取本次操作的目标标识
    /// </summary>
    /// <remarks>
    /// 优先取路由里的 id、fingerprint 或 key。
    /// 没有路由目标时，取响应里的插件、作者指纹或访问标识。
    /// 都没有时，对全局单例写操作取固定资源标识，其余为空。
    /// </remarks>
    /// <param name="context">动作执行上下文</param>
    /// <param name="executed">动作执行结果，异常路径为空</param>
    /// <param name="action">控制器与动作名</param>
    /// <returns>目标标识，没有目标时为空</returns>
    private static string? ResolveTarget(ActionExecutingContext context, ActionExecutedContext? executed, string action)
    {
        var routeTarget = new[] { "id", "fingerprint", "key" }
            .Select(key => context.RouteData.Values.TryGetValue(key, out var value) ? value?.ToString() : null)
            .FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value));
        if (!string.IsNullOrWhiteSpace(routeTarget))
        {
            return routeTarget;
        }

        var responseTarget = executed?.Result switch
        {
            ConflictObjectResult { Value: FurionSandboxTrustDenial denial } => denial.PluginId,
            ConflictObjectResult { Value: FurionSandboxIdentityDenial denial } => denial.PluginId,
            ObjectResult { Value: FurionSandboxTrustedAuthorRow row } => row.Fingerprint,
            ObjectResult { Value: FurionSandboxAccessCreated created } => created.Id,
            ObjectResult { Value: FurionSandboxOperationResult result } when result.Plugins.Count > 0 => result.Plugins[^1],
            _ => null
        };
        return !string.IsNullOrWhiteSpace(responseTarget)
            ? responseTarget
            : s_globalTargets.TryGetValue(action, out var globalTarget) ? globalTarget : null;
    }
}
