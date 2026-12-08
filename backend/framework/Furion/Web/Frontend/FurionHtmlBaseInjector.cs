// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Frontend;

/// <summary>
/// 入口 HTML 的基地址注入
/// </summary>
/// <remarks>
/// 只处理没有 base 标签的 HTML。
/// </remarks>
internal static class FurionHtmlBaseInjector
{
    /// <summary>
    /// 允许注入的最大 HTML 字节数，4 MiB
    /// </summary>
    internal const long MaxHtmlBytes = 4 * 1024 * 1024;

    /// <summary>
    /// 判断 HTML 是否已声明 base 标签
    /// </summary>
    /// <param name="html">HTML 文本</param>
    /// <returns>已声明时为真</returns>
    internal static bool ContainsBase(string html) => html.Contains("<base", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 在 HTML 中插入 base 标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">基地址</param>
    /// <returns>注入后的 HTML，已声明 base 时返回原文本</returns>
    internal static string Inject(string html, string baseHref)
    {
        if (ContainsBase(html))
        {
            return html;
        }

        var tag = "<base href=\"" + HtmlEncoder.Default.Encode(baseHref) + "\">";
        var headIndex = html.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
        if (headIndex >= 0)
        {
            var headEnd = html.IndexOf('>', headIndex + 1);
            if (headEnd >= 0)
            {
                return html.Insert(headEnd + 1, tag);
            }
        }

        var htmlIndex = html.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
        if (htmlIndex < 0)
        {
            return tag + html;
        }

        var htmlEnd = html.IndexOf('>', htmlIndex + 1);
        return htmlEnd >= 0 ? html.Insert(htmlEnd + 1, tag) : tag + html;
    }
}
