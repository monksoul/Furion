// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Furion.Tests.PagesPlugin.Pages;

/// <summary>
/// 页面过滤器、复杂绑定与视图组件验收页
/// </summary>
/// <remarks>
/// 路由参数、查询参数与表单字段分别绑定到独立属性，页面过滤器写入请求标记。
/// </remarks>
[PageAudit]
public sealed class FeaturesModel : PageModel
{
    /// <summary>
    /// 查询参数
    /// </summary>
    [FromQuery]
    public string? Query { get; set; }

    /// <summary>
    /// 路由参数
    /// </summary>
    [FromRoute]
    public int? Id { get; set; }

    /// <summary>
    /// 表单字段
    /// </summary>
    [BindProperty]
    [FromForm]
    public string? Name { get; set; }

    /// <summary>
    /// 页面过滤器写入的标记
    /// </summary>
    public string FilterMarker => HttpContext.Items[PageAuditAttribute.ItemKey] as string ?? "missing";

    /// <summary>
    /// 处理 GET 请求
    /// </summary>
    public void OnGet()
    {
    }
}
