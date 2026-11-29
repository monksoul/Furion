// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Furion.Tests.PagesPlugin2.Pages;

/// <summary>
/// 代码后置页面模型
/// </summary>
/// <remarks>
/// 页面模型继承 PageModel 并注入本插件注册的按请求作用域服务。
/// </remarks>
public sealed class CodeBehindModel : PageModel
{
    /// <summary>
    /// 本插件按请求作用域服务
    /// </summary>
    private readonly IPagesPluginScopedService _service;

    /// <summary>
    /// 初始化代码后置页面模型
    /// </summary>
    /// <param name="service">本插件按请求作用域服务</param>
    public CodeBehindModel(IPagesPluginScopedService service)
    {
        _service = service;
    }

    /// <summary>
    /// 绑定属性
    /// </summary>
    [BindProperty]
    public string? Message { get; set; }

    /// <summary>
    /// 服务插件标识标记
    /// </summary>
    public string Marker => _service.Marker;

    /// <summary>
    /// 服务按请求实例标识
    /// </summary>
    public string InstanceId => _service.InstanceId;

    /// <summary>
    /// 页面模型类型所属程序集名
    /// </summary>
    public string ModelAssembly => GetType().Assembly.GetName().Name!;

    /// <summary>
    /// 处理 GET 请求
    /// </summary>
    public void OnGet()
    {
        Message ??= "get-default";
    }

    /// <summary>
    /// 处理 POST 请求
    /// </summary>
    public void OnPost()
    {
        Message = "posted:" + (Message ?? string.Empty);
    }
}
