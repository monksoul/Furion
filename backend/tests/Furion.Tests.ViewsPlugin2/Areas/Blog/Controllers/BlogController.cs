// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.ViewsPlugin2.Areas.Blog.Controllers;

/// <summary>
/// Blog 区域下的页面控制器
/// </summary>
/// <remarks>
/// 区域名、控制器名和视图相对路径与第一个视图插件完全相同，只有内容不同。
/// 用它检查两个插件的区域视图不会互相影响。
/// </remarks>
[Area("Blog")]
[AllowAnonymous]
public sealed class BlogController : Controller
{
    /// <summary>
    /// 区域首页
    /// </summary>
    /// <returns>渲染后的区域首页</returns>
    [HttpGet]
    public IActionResult Index() => View();
}
