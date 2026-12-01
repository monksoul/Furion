// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ViewsPlugin2.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Furion.Tests.ViewsPlugin2.Controllers;

/// <summary>
/// 展示插件视图的页面控制器
/// </summary>
/// <remarks>
/// 控制器名和视图相对路径与第一个视图插件相同。
/// 同名动作内容不同，动作数量比第一个插件少。
/// 两个插件的视图不会互相影响。
/// </remarks>
[AllowAnonymous]
public sealed class PageController : Controller
{
    /// <summary>
    /// 首页
    /// </summary>
    /// <returns>渲染后的首页</returns>
    [HttpGet("index")]
    [HttpGet]
    public IActionResult Index() => View(new PageModel { Title = "Views Plugin Two", Message = "hello from views two" });

    /// <summary>
    /// 关于页
    /// </summary>
    /// <returns>渲染后的关于页</returns>
    [HttpGet]
    public IActionResult About() => View(new PageModel { Title = "About Two", Message = "conventional routing two" });

    /// <summary>
    /// 错误页
    /// </summary>
    /// <remarks>
    /// 共享视图 <c>Error</c> 与第一个视图插件同名，错误页按插件标识隔离命中。
    /// </remarks>
    /// <returns>渲染后的错误页</returns>
    [HttpGet]
    public IActionResult Error() => View("Error", new PageModel { Title = "Error Two", Message = "boom two" });

    /// <summary>
    /// 重定向样例
    /// </summary>
    /// <returns>重定向到关于页</returns>
    [HttpGet]
    public IActionResult Go() => RedirectToAction(nameof(About));

    /// <summary>
    /// 本地重定向样例
    /// </summary>
    /// <returns>重定向到插件首页</returns>
    [HttpGet]
    public IActionResult LocalGo() => LocalRedirect("~/index");

    /// <summary>
    /// 链接生成器样例
    /// </summary>
    /// <param name="linkGenerator">链接生成器</param>
    /// <returns>生成的关于页 URL</returns>
    [HttpGet]
    public IActionResult LinkGen([FromServices] LinkGenerator linkGenerator) =>
        Content(linkGenerator.GetPathByAction(HttpContext, nameof(About), "Page") ?? string.Empty);
}
