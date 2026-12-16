// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Sandbox.HostMonitoring;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 宿主监控控制器
/// </summary>
/// <remarks>
/// 读取宿主系统信息、应用信息、硬件资源与采样趋势。
/// 控制器级权限为 <c>host.view</c>，只读且不修改宿主状态。
/// </remarks>
/// <param name="monitor">宿主监控读取面</param>
[FurionController]
[Route("host/monitor")]
[FurionPermission(FurionSandboxPermissions.ViewHost, "View host system information")]
public sealed class HostMonitorController(IFurionSandboxHostMonitor monitor)
{
    /// <summary>
    /// 读取宿主监控快照
    /// </summary>
    /// <returns>宿主监控快照</returns>
    [HttpGet]
    public IActionResult Snapshot() => new OkObjectResult(monitor.CreateSnapshot());
}
