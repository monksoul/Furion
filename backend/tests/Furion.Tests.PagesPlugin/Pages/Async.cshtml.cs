// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Furion.Tests.PagesPlugin.Pages;

/// <summary>
/// 异步处理器页面模型
/// </summary>
/// <remarks>
/// 用异步处理器、视图内注入与 TempData 验证原生页面特性在插件槽内可用。
/// </remarks>
public sealed class AsyncModel : PageModel
{
    /// <summary>
    /// 本插件按请求作用域服务
    /// </summary>
    private readonly IPagesPluginScopedService _service;

    /// <summary>
    /// 初始化异步处理器页面模型
    /// </summary>
    /// <param name="service">本插件按请求作用域服务</param>
    public AsyncModel(IPagesPluginScopedService service)
    {
        _service = service;
    }

    /// <summary>
    /// 服务插件标识标记
    /// </summary>
    public string Marker => _service.Marker;

    /// <summary>
    /// 处理 GET 请求
    /// </summary>
    /// <returns>异步任务</returns>
    public Task OnGetAsync()
    {
        TempData["Notice"] = "async-tempdata";
        return Task.CompletedTask;
    }

    /// <summary>
    /// 处理命名 GET 请求
    /// </summary>
    /// <returns>异步任务</returns>
    public Task OnGetNamedAsync()
    {
        TempData["Notice"] = "named-handler";
        return Task.CompletedTask;
    }
}
