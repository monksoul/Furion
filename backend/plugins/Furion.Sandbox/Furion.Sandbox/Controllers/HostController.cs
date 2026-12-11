// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting;
using Furion.Mvc;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 宿主生命周期控制器
/// </summary>
/// <remarks>
/// 控制器路由挂在统一前缀下，默认 <c>/furion/host</c>。
/// 控制器级权限为 <c>host.restart</c>。
/// 重启结果写管理审计，未提供日志工厂时不写。
/// </remarks>
/// <param name="lifecycle">宿主受管生命周期</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="loggerFactory">日志工厂，默认空时不写管理审计</param>
/// <param name="auditStore">管理操作审计存储，默认空时不落盘</param>
[FurionController]
[FurionSandboxAudit]
[Route("host")]
[FurionPermission(FurionSandboxPermissions.RestartHost, "Restart host")]
public sealed class HostController(IFurionHostLifecycle lifecycle, IHttpContextAccessor httpContextAccessor, ILoggerFactory? loggerFactory = null, FurionSandboxAuditStore? auditStore = null)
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
    /// 受管重启宿主
    /// </summary>
    /// <remarks>
    /// 重启在后台执行，最多 500 毫秒内按结果返回 202 或 503。
    /// 未在 500 毫秒内完成时也先回 202。
    /// 202 之后的失败只写管理审计，由客户端轮询 <c>/health</c> 确认。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>重启结果</returns>
    [HttpPost("restart")]
    public async Task<IActionResult> Restart(CancellationToken cancellationToken)
    {
        var operatorName = OperatorName ?? "unknown";
        var traceId = httpContextAccessor.HttpContext?.TraceIdentifier;
        var restartTask = Task.Run(() => lifecycle.RestartAsync(CancellationToken.None));
        var completed = await Task.WhenAny(restartTask, Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken)).ConfigureAwait(false);
        if (completed == restartTask)
        {
            FurionRestartResult result;
            try
            {
                result = await restartTask.ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                _audit?.LogError(exception, "Host administration restart failed for operator {Operator}.", operatorName);
                RecordRestartAudit(FurionSandboxAuditStore.FaultedOutcome, StatusCodes.Status500InternalServerError, operatorName, traceId);
                return new ObjectResult(new FurionSandboxHostRestartResult(false, exception.Message)) { StatusCode = StatusCodes.Status503ServiceUnavailable };
            }

            _audit?.LogInformation(
                "Host administration {Action} by operator {Operator} with outcome {Outcome}.",
                "restart",
                operatorName,
                result.Restarted ? "restarted" : "failed");
            RecordRestartAudit(result.Restarted ? FurionSandboxAuditStore.SucceededOutcome : FurionSandboxAuditStore.FaultedOutcome, StatusCodes.Status202Accepted, operatorName, traceId);
            return result.Restarted
                ? new ObjectResult(new FurionSandboxHostRestartResult(true, null)) { StatusCode = StatusCodes.Status202Accepted }
                : new ObjectResult(new FurionSandboxHostRestartResult(false, result.FailureReason)) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }

        _ = ObserveRestartAsync(restartTask, operatorName, traceId);
        return new ObjectResult(new FurionSandboxHostRestartResult(true, null)) { StatusCode = StatusCodes.Status202Accepted };
    }

    /// <summary>
    /// 观察后台重启结果并写管理审计
    /// </summary>
    /// <param name="restartTask">重启任务</param>
    /// <param name="operatorName">请求开始时的操作者名称</param>
    /// <param name="traceId">请求开始时的追踪标识</param>
    private async Task ObserveRestartAsync(Task<FurionRestartResult> restartTask, string operatorName, string? traceId)
    {
        try
        {
            var result = await restartTask.ConfigureAwait(false);
            _audit?.LogInformation(
                "Host administration {Action} by operator {Operator} with outcome {Outcome}.",
                "restart",
                operatorName,
                result.Restarted ? "restarted" : "failed");
            RecordRestartAudit(result.Restarted ? FurionSandboxAuditStore.SucceededOutcome : FurionSandboxAuditStore.FaultedOutcome, StatusCodes.Status202Accepted, operatorName, traceId);
        }
        catch (Exception exception)
        {
            _audit?.LogError(exception, "Host administration restart failed in the background for operator {Operator}.", operatorName);
            RecordRestartAudit(FurionSandboxAuditStore.FaultedOutcome, StatusCodes.Status500InternalServerError, operatorName, traceId);
        }
    }

    /// <summary>
    /// 落一条重启管理审计
    /// </summary>
    /// <remarks>
    /// 202 之后的最终结果也落盘，不依赖易失日志。
    /// </remarks>
    /// <param name="outcome">结果</param>
    /// <param name="statusCode">状态码</param>
    /// <param name="operatorName">请求开始时的操作者</param>
    /// <param name="traceId">请求开始时的追踪标识</param>
    private void RecordRestartAudit(string outcome, int statusCode, string operatorName, string? traceId)
    {
        _ = auditStore?.Record(new FurionSandboxAuditEntry(
            DateTimeOffset.UtcNow,
            operatorName,
            "Host.Restart",
            "host",
            outcome,
            statusCode,
            traceId));
    }
}
