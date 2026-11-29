// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Furion.Tests.PagesPlugin.Rcl.Pages;

/// <summary>
/// Razor 类库页面模型
/// </summary>
public sealed class RclModel : PageModel
{
    /// <summary>
    /// 页面消息
    /// </summary>
    public string Message => "from-rcl";

    /// <summary>
    /// 处理 GET 请求
    /// </summary>
    public void OnGet()
    {
    }
}
