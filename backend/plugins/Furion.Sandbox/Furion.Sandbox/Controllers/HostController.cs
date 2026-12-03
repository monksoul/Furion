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
[FurionController]
[FurionSandboxAudit]
[Route("host")]
[FurionPermission(FurionSandboxPermissions.RestartHost, "Restart host")]
public sealed class HostController(IFurionHostLifecycle lifecycle, IHttpContextAccessor httpContextAccessor, ILoggerFactory? loggerFactory = null)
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
    /// 后台启动重启，最多等 500 毫秒观察是否立即完成。
    /// 立即完成时按结果返回 202 或 503，未完成时先回 202。
    /// 202 之后的失败只写管理审计和日志，由客户端轮询 <c>/health</c>。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>重启结果</returns>
    [HttpPost("restart")]
    public async Task<IActionResult> Restart(CancellationToken cancellationToken)
    {
        var operatorName = OperatorName ?? "unknown";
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
                return new ObjectResult(new FurionSandboxHostRestartResult(false, exception.Message)) { StatusCode = StatusCodes.Status503ServiceUnavailable };
            }

            _audit?.LogInformation(
                "Host administration {Action} by operator {Operator} with outcome {Outcome}.",
                "restart",
                operatorName,
                result.Restarted ? "restarted" : "failed");
            return result.Restarted
                ? new ObjectResult(new FurionSandboxHostRestartResult(true, null)) { StatusCode = StatusCodes.Status202Accepted }
                : new ObjectResult(new FurionSandboxHostRestartResult(false, result.FailureReason)) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }

        _audit?.LogInformation(
            "Host administration {Action} by operator {Operator} with outcome {Outcome}.",
            "restart",
            operatorName,
            "accepted");
        _ = ObserveRestartAsync(restartTask, operatorName);
        return new ObjectResult(new FurionSandboxHostRestartResult(true, null)) { StatusCode = StatusCodes.Status202Accepted };
    }

    /// <summary>
    /// 观察后台重启结果并写管理审计
    /// </summary>
    /// <param name="restartTask">重启任务</param>
    /// <param name="operatorName">操作者名称</param>
    private async Task ObserveRestartAsync(Task<FurionRestartResult> restartTask, string operatorName)
    {
        try
        {
            var result = await restartTask.ConfigureAwait(false);
            _audit?.LogInformation(
                "Host administration {Action} by operator {Operator} with outcome {Outcome}.",
                "restart",
                operatorName,
                result.Restarted ? "restarted" : "failed");
        }
        catch (Exception exception)
        {
            _audit?.LogError(exception, "Host administration restart failed in the background for operator {Operator}.", operatorName);
        }
    }
}
