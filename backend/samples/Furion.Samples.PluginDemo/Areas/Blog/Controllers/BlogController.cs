// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;

namespace Furion.Samples.PluginDemo.Areas.Blog.Controllers;

/// <summary>
/// 博客区域页面控制器
/// </summary>
/// <remarks>
/// 按约定路径暴露，视图落在本插件区域视图目录。
/// </remarks>
[Area("Blog")]
public sealed class BlogController : Controller
{
    /// <summary>
    /// 区域首页
    /// </summary>
    /// <returns>渲染后的区域首页</returns>
    [HttpGet]
    public IActionResult Index() => View();
}
