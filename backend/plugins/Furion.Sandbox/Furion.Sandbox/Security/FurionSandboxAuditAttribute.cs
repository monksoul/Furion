// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Sandbox.Security;

/// <summary>
/// 管理写操作审计过滤器
/// </summary>
/// <remarks>
/// 只记非 GET 请求，成功、拒绝与失败都落一条记录。
/// 动作名取控制器与动作，目标取自路由的 id、fingerprint 或 key。
/// 审计写失败不影响操作结果。
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class FurionSandboxAuditAttribute : Attribute, IAsyncActionFilter
{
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
            Record(context, FurionSandboxAuditStore.FaultedOutcome, StatusCodes.Status500InternalServerError);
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
        Record(context, outcome, statusCode);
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
    /// <param name="outcome">结果</param>
    /// <param name="statusCode">状态码</param>
    private static void Record(ActionExecutingContext context, string outcome, int statusCode)
    {
        var store = context.HttpContext.RequestServices.GetService<FurionSandboxAuditStore>();
        if (store is null)
        {
            return;
        }

        var routeValues = context.ActionDescriptor.RouteValues;
        var action = (routeValues.TryGetValue("controller", out var controller) ? controller : "unknown")
            + "."
            + (routeValues.TryGetValue("action", out var name) ? name : "unknown");
        var target = new[] { "id", "fingerprint", "key" }
            .Select(key => context.RouteData.Values.TryGetValue(key, out var value) ? value?.ToString() : null)
            .FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value));
        _ = store.Record(new FurionSandboxAuditEntry(
            DateTimeOffset.UtcNow,
            context.HttpContext.User.Identity?.Name ?? "unknown",
            action,
            target,
            outcome,
            statusCode,
            context.HttpContext.TraceIdentifier));
    }
}
