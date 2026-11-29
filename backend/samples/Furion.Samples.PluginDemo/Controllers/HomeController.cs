// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Samples.PluginDemo.Models;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Samples.PluginDemo.Controllers;

/// <summary>
/// 页面控制器
/// </summary>
/// <remarks>
/// 按约定路径暴露。
/// </remarks>
public sealed class HomeController : Controller
{
    /// <summary>
    /// 首页
    /// </summary>
    /// <returns>渲染后的首页</returns>
    [HttpGet]
    public IActionResult Index() => View(new HomeModel
    {
        Message = "This is an MVC view page bundled with the plugin.",
        Heartbeats = DemoState.Heartbeats,
        Pings = DemoState.Pings
    });

    /// <summary>
    /// 重定向回首页
    /// </summary>
    /// <remarks>
    /// 落点自动收在插件公开前缀下。
    /// </remarks>
    /// <returns>重定向结果</returns>
    [HttpGet]
    public IActionResult Back() => LocalRedirect("~/Home/Index");
}
