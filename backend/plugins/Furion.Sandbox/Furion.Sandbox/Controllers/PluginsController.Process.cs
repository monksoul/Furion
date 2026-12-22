// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的进程信息成员
/// </summary>
public sealed partial class PluginsController
{
    /// <summary>
    /// 读取进程型插件的运行信息
    /// </summary>
    /// <remarks>
    /// 只读，不修改插件状态。
    /// 插件不是进程型或进程未运行时返回 404 空 body。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <returns>进程运行信息行，进程未运行时为 404</returns>
    [HttpGet("{id}/process")]
    public IActionResult Process(string id)
    {
        var runtime = processObservation?.GetProcessRuntime(id);
        if (runtime is null)
        {
            return new NotFoundResult();
        }

        return new OkObjectResult(new FurionSandboxPluginProcessRow(
            runtime.PluginId,
            runtime.ProcessId,
            runtime.StartedAtUtc,
            runtime.UptimeSeconds,
            runtime.CpuUsagePercent,
            runtime.WorkingSetBytes,
            runtime.DiskReadBytesPerSecond,
            runtime.DiskWriteBytesPerSecond));
    }
}
