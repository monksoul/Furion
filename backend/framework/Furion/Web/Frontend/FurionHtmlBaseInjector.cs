// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Web.Frontend;

/// <summary>
/// 入口 HTML 的基地址注入
/// </summary>
/// <remarks>
/// 无 <c>base</c> 标签时注入规范基址。
/// 模板默认的根相对 <c>base</c> 归一化为规范基址。
/// 显式非默认 <c>base</c> 保留。
/// </remarks>
internal static partial class FurionHtmlBaseInjector
{
    /// <summary>
    /// 允许注入的最大 HTML 字节数，4 MiB
    /// </summary>
    internal const long MaxHtmlBytes = 4 * 1024 * 1024;

    /// <summary>
    /// 基址标签
    /// </summary>
    [GeneratedRegex(@"<base\b(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.IgnoreCase)]
    private static partial Regex BaseTagRegex();

    /// <summary>
    /// 基址标签的 <c>href</c> 值
    /// </summary>
    [GeneratedRegex(@"\s+href\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s/>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex HrefValueRegex();

    /// <summary>
    /// 注入或归一化基址标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">规范基地址</param>
    /// <returns>处理后 HTML</returns>
    internal static string Inject(string html, string baseHref)
    {
        var tag = BaseTagRegex().Match(html);
        if (!tag.Success)
        {
            return InsertBaseTag(html, baseHref);
        }

        var encoded = HtmlEncoder.Default.Encode(baseHref);
        var href = HrefValueRegex().Match(tag.Value);
        if (!href.Success)
        {
            var tagEnd = tag.Index + tag.Length - 1;
            var insertAt = tagEnd;
            while (insertAt > tag.Index && char.IsWhiteSpace(html[insertAt - 1]))
            {
                insertAt--;
            }

            if (insertAt > tag.Index && html[insertAt - 1] == '/')
            {
                insertAt--;
            }

            return html[..insertAt] + " href=\"" + encoded + "\"" + html[insertAt..];
        }

        var value = href.Groups["value"];
        if (!IsTemplateDefaultBase(value.Value))
        {
            return html;
        }

        var start = tag.Index + value.Index;
        return html[..start] + encoded + html[(start + value.Length)..];
    }

    /// <summary>
    /// 插入基址标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">规范基地址</param>
    /// <returns>处理后 HTML</returns>
    private static string InsertBaseTag(string html, string baseHref)
    {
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

    /// <summary>
    /// 是否模板默认根相对基址
    /// </summary>
    /// <param name="value"><c>href</c> 值</param>
    /// <returns>是默认值返回真</returns>
    private static bool IsTemplateDefaultBase(string value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim() is "/" or "./";
}
