// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.PagesPlugin.Pages;

/// <summary>
/// 插件视图组件
/// </summary>
/// <remarks>
/// 视图位于 <c>Pages/Shared/Components/Plugin/Default.cshtml</c>。
/// </remarks>
public sealed class PluginViewComponent : ViewComponent
{
    /// <summary>
    /// 渲染视图组件
    /// </summary>
    /// <param name="text">显示文本，默认 vc-default</param>
    /// <returns>视图组件结果</returns>
    public IViewComponentResult Invoke(string text = "vc-default") => View("Default", text);
}
