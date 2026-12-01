// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.OpenApiPlugin.Controllers;

/// <summary>
/// OpenAPI 文档插件探针控制器
/// </summary>
/// <remarks>
/// 类型允许匿名访问，<c>Ping</c> 返回固定文本。
/// 文档生成把本插件控制器算进接口面。
/// </remarks>
[AllowAnonymous]
public sealed class OpenApiProbeController : Controller
{
    /// <summary>
    /// 探针动作
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet]
    public IActionResult Ping() => Content("openapi-probe-pong");

    /// <summary>
    /// 回显动作
    /// </summary>
    /// <param name="id">编号参数</param>
    /// <returns>回显文本</returns>
    [HttpGet]
    public IActionResult Echo(string id) => Content(id);
}
