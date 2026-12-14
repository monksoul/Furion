// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Samples.RequestMonitor.Controllers;

/// <summary>
/// 请求观测页面控制器
/// </summary>
/// <remarks>
/// 页面默认路径为 <c>/furion/sample-request-monitor/monitor</c>。
/// 页面每 2 秒整页刷新一次，不依赖客户端脚本。
/// </remarks>
[AllowAnonymous]
[Route("monitor")]
public sealed class MonitorController : Controller
{
    /// <summary>
    /// 观测存储
    /// </summary>
    private readonly RequestTrafficStore _store;

    /// <summary>
    /// 初始化页面控制器
    /// </summary>
    /// <param name="store">观测存储</param>
    /// <exception cref="ArgumentNullException">存储为空时抛出</exception>
    public MonitorController(RequestTrafficStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>
    /// 观测面板
    /// </summary>
    /// <param name="limit">最近请求条数，默认 50</param>
    /// <returns>渲染后的面板</returns>
    [HttpGet]
    public IActionResult Index(int? limit) => View(_store.Snapshot(limit ?? 50));

    /// <summary>
    /// 清空记录并回到面板
    /// </summary>
    /// <returns>重定向结果</returns>
    [HttpPost("clear")]
    public IActionResult Clear()
    {
        _store.Clear();
        return LocalRedirect("~/monitor");
    }
}
