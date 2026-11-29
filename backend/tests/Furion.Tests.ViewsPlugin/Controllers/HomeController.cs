// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.ViewsPlugin.Controllers;

/// <summary>
/// 约定路由与视图链接生成样例
/// </summary>
public sealed class HomeController : Controller
{
    /// <summary>
    /// 首页
    /// </summary>
    /// <returns>渲染后的首页</returns>
    [HttpGet]
    public IActionResult Index() => View();

    /// <summary>
    /// 返回首页
    /// </summary>
    /// <returns>重定向结果</returns>
    [HttpGet]
    public IActionResult Back() => RedirectToAction(nameof(Index));
}
