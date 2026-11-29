// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 热安装演示控制器
/// </summary>
/// <remarks>
/// 构造时注入插件自己注册的服务，用来确认插件控制器走宿主 MVC 管线且只拿到本插件服务。
/// 路由由大脑按插件前缀拼接，控制器里不写前缀。
/// </remarks>
/// <param name="service">插件构建期注册的标记服务</param>
[FurionController]
public sealed class HotController(HotService service) : Controller
{
    /// <summary>
    /// 返回固定标记，确认控制器动作可被调用
    /// </summary>
    /// <returns>固定标记</returns>
    [HttpGet("ping")]
    public string Ping() => "hot-pong";

    /// <summary>
    /// 返回插件服务的固定编号，确认控制器拿到本插件注册的服务
    /// </summary>
    /// <returns>服务的固定编号</returns>
    [HttpGet("service")]
    public string Service() => service.Id;

    /// <summary>
    /// 需要登录的控制器动作，验证清单匿名不会削弱控制器授权
    /// </summary>
    /// <returns>固定标记</returns>
    [HttpGet("secure")]
    [Authorize]
    public string Secure() => "hot-secure";

    /// <summary>
    /// 渲染插件自带视图
    /// </summary>
    /// <remarks>
    /// 视图随插件程序集一起编译，加载与卸载跟随插件生命周期。
    /// </remarks>
    /// <returns>渲染后的视图</returns>
    [HttpGet("view")]
    public IActionResult ViewsDemo() => View("Index");
}
