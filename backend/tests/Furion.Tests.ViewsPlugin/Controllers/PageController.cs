// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ViewsPlugin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Furion.Tests.ViewsPlugin.Controllers;

/// <summary>
/// 展示插件视图的页面控制器
/// </summary>
/// <remarks>
/// 继承 <see cref="Controller" /> 就会被原生路由管线识别。
/// 动作路由自动挂到 <c>/furion/{插件标识}</c> 前缀下，不用加 <c>[FurionController]</c> 特性。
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
    public IActionResult Index() => View(new PageModel { Title = "Views Plugin", Message = "hello from views" });

    /// <summary>
    /// 关于页
    /// </summary>
    /// <remarks>
    /// 动作上不指定路由模板时按约定路径 <c>/furion/{插件标识}/Page/About</c> 暴露。
    /// </remarks>
    /// <returns>渲染后的关于页</returns>
    [HttpGet]
    public IActionResult About() => View(new PageModel { Title = "About", Message = "conventional routing" });

    /// <summary>
    /// 只写 HTTP 谓词不写路径的动作
    /// </summary>
    /// <returns>固定字符串 verb-only-root</returns>
    [HttpGet]
    public IActionResult VerbOnly() => Content("verb-only-root");

    /// <summary>
    /// 同一动作挂多条路由
    /// </summary>
    /// <returns>固定字符串 multi</returns>
    [HttpGet("multi")]
    [HttpGet("multi-alias")]
    public IActionResult Multi() => Content("multi");

    /// <summary>
    /// 错误页
    /// </summary>
    /// <remarks>
    /// 显式按共享视图名渲染 <c>Error</c>，共享目录下的错误视图按插件标识隔离命中。
    /// </remarks>
    /// <returns>渲染后的错误页</returns>
    [HttpGet]
    public IActionResult Error() => View("Error", new PageModel { Title = "Error", Message = "boom" });

    /// <summary>
    /// 重定向样例
    /// </summary>
    /// <remarks>
    /// 动作里只写动作名，框架按当前插件作用域把跳转地址补到插件公开前缀下。
    /// </remarks>
    /// <returns>重定向到关于页</returns>
    [HttpGet]
    public IActionResult Go() => RedirectToAction(nameof(About));

    /// <summary>
    /// 本地重定向样例
    /// </summary>
    /// <remarks>
    /// 插件里写 <c>~/</c> 开头的本地路径，框架自动改写成插件静态资产前缀。
    /// </remarks>
    /// <returns>重定向到插件首页</returns>
    [HttpGet]
    public IActionResult LocalGo() => LocalRedirect("~/index");

    /// <summary>
    /// 链接生成器样例
    /// </summary>
    /// <remarks>
    /// 直接注入 <see cref="LinkGenerator" /> 生成动作地址，框架按当前插件作用域自动带上插件标识。
    /// </remarks>
    /// <param name="linkGenerator">链接生成器</param>
    /// <returns>生成的关于页 URL</returns>
    [HttpGet]
    public IActionResult LinkGen([FromServices] LinkGenerator linkGenerator) =>
        Content(linkGenerator.GetPathByAction(HttpContext, nameof(About), "Page") ?? string.Empty);
}
