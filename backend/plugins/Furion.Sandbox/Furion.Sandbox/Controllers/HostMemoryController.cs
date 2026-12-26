// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Sandbox.HostMonitoring;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 宿主内存控制器
/// </summary>
/// <remarks>
/// 强制回收一次托管内存，回收结果写管理审计。
/// 控制器级权限为 <c>host.collect-garbage</c>。
/// 已有回收在进行中时回 409。
/// </remarks>
/// <param name="collector">宿主垃圾回收执行面</param>
[FurionController]
[FurionSandboxAudit]
[Route("host/memory")]
[FurionPermission(FurionSandboxPermissions.CollectGarbage, "Collect garbage")]
public sealed class HostMemoryController(IFurionSandboxGarbageCollector collector)
{
    /// <summary>
    /// 已有回收在进行中的稳定错误码
    /// </summary>
    private const string InProgressCode = "host.garbage_collection_in_progress";

    /// <summary>
    /// 强制回收一次托管内存
    /// </summary>
    /// <returns>回收结果</returns>
    [HttpPost("collect")]
    public IActionResult Collect()
    {
        var row = collector.Collect();
        return row is null
            ? new ObjectResult(new FurionSandboxGarbageCollectionDenial(InProgressCode, "A garbage collection is already running.")) { StatusCode = StatusCodes.Status409Conflict }
            : new OkObjectResult(row);
    }
}
