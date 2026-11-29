// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugin1.Models;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Plugin1.Controllers;

/// <summary>
/// 页面控制器
/// </summary>
/// <remarks>
/// 路由路径按约定映射到 /furion/{插件标识}/Home/Index。
/// 动作只标 HTTP 动词，不要手写路由模板。
/// 模板默认不要求认证，加 [Authorize] 后访问页面直接 401。
/// 需要认证时给控制器加上 [Authorize]，并在宿主里注册对应的认证方案。
/// </remarks>
public sealed class HomeController : Controller
{
    /// <summary>
    /// 首页
    /// </summary>
    /// <returns>渲染后的首页</returns>
    [HttpGet]
    public IActionResult Index() => View(new HomeModel { Title = "Furion.Plugin1", Message = "hello from a plugin view" });
}
