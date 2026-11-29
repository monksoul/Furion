// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Samples.OpenApi.Controllers;

/// <summary>
/// 授权演示控制器
/// </summary>
/// <remarks>
/// 匿名接口直接可达，受保护接口需要在文档界面 Authorize 里填令牌。
/// </remarks>
[Route("openapi-demo")]
public sealed class OpenApiDemoController : ControllerBase
{
    /// <summary>
    /// 匿名接口
    /// </summary>
    /// <returns>固定文本</returns>
    [HttpGet("public")]
    [AllowAnonymous]
    public IActionResult Public() => Content("openapi-public-ok");

    /// <summary>
    /// 受保护接口
    /// </summary>
    /// <returns>当前用户与固定文本</returns>
    [HttpGet("protected")]
    [Authorize]
    public IActionResult Protected() => Content("openapi-protected-ok for " + (User.Identity?.Name ?? "anonymous"));
}
