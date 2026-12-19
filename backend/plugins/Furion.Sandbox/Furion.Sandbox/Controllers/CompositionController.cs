// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Mvc;
using Furion.Sandbox.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 模块装配快照控制器
/// </summary>
/// <remarks>
/// 全部动作需要权限码 <c>host.view</c>。
/// 返回启动后的实际装配顺序与全部服务注册记录。
/// </remarks>
/// <param name="moduleSnapshot">模块装配快照</param>
[FurionController]
[Route("host/composition")]
[FurionPermission(FurionSandboxPermissions.ViewHost, "View host composition")]
public sealed class CompositionController(IFurionModuleSnapshot moduleSnapshot)
{
    /// <summary>
    /// 读取模块装配快照
    /// </summary>
    /// <remarks>
    /// 返回启动后的实际装配顺序与全部服务注册记录。
    /// </remarks>
    /// <returns>模块装配快照响应</returns>
    [HttpGet]
    public IActionResult Composition()
    {
        var modules = moduleSnapshot.GetModules()
            .Select(static step => new FurionSandboxModuleStepRow(
                step.Index,
                step.ModuleTypeName,
                step.AssemblyName,
                step.PluginId,
                step.Source.ToString().ToLowerInvariant(),
                step.AfterTypeNames,
                step.BeforeTypeNames))
            .ToArray();
        var services = moduleSnapshot.GetServices()
            .Select(static registration => new FurionSandboxServiceRegistrationRow(
                registration.ServiceTypeName,
                registration.ServiceAssemblyName,
                registration.ImplementationTypeName,
                registration.Lifetime.ToString().ToLowerInvariant(),
                registration.Source.ToString().ToLowerInvariant(),
                registration.Count))
            .ToArray();
        return new OkObjectResult(new FurionSandboxCompositionRow(modules, services));
    }
}
