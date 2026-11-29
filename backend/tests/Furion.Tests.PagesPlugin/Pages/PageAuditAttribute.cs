// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.Filters;

namespace Furion.Tests.PagesPlugin.Pages;

/// <summary>
/// 页面过滤器验收标记
/// </summary>
/// <remarks>
/// 在页面处理器执行前写入请求项，页面通过请求项确认过滤器已运行。
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PageAuditAttribute : Attribute, IPageFilter
{
    /// <summary>
    /// 请求项键
    /// </summary>
    public const string ItemKey = "pages-plugin.page-filter";

    /// <inheritdoc />
    public void OnPageHandlerSelected(PageHandlerSelectedContext context)
    {
    }

    /// <inheritdoc />
    public void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        context.HttpContext.Items[ItemKey] = "page-filter-ran";
    }

    /// <inheritdoc />
    public void OnPageHandlerExecuted(PageHandlerExecutedContext context)
    {
    }
}
