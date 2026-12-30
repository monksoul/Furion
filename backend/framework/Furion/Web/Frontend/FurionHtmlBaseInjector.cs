// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Web.Frontend;

/// <summary>
/// 入口 HTML 的基地址与路由前缀注入
/// </summary>
/// <remarks>
/// 无 <c>base</c> 时注入规范基址，模板默认的根相对基址归一化为规范基址。
/// 显式非默认 <c>base</c> 保留。
/// 指定根槽路由前缀时注入 <c>furion-route-prefix</c> meta 标签。
/// </remarks>
internal static partial class FurionHtmlBaseInjector
{
    /// <summary>
    /// 允许注入的最大 HTML 字节数，4 MiB
    /// </summary>
    internal const long MaxHtmlBytes = 4 * 1024 * 1024;

    /// <summary>
    /// 根槽路由前缀 meta 名称
    /// </summary>
    internal const string RoutePrefixMetaName = "furion-route-prefix";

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
    /// meta 标签的 <c>name</c> 值
    /// </summary>
    [GeneratedRegex(@"\s+name\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s/>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex NameValueRegex();

    /// <summary>
    /// meta 标签的 <c>content</c> 值
    /// </summary>
    [GeneratedRegex(@"\s+content\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s/>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex ContentValueRegex();

    /// <summary>
    /// meta 标签
    /// </summary>
    [GeneratedRegex(@"<meta\b(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaTagRegex();

    /// <summary>
    /// 注入或归一化基址与根槽路由前缀
    /// </summary>
    /// <remarks>
    /// 未指定根槽路由前缀时只处理基址标签。
    /// 路由前缀 meta 已存在且值一致时不改动该 meta。
    /// </remarks>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">规范基地址</param>
    /// <param name="routePrefix">根槽路由前缀，非根槽为空</param>
    /// <returns>处理后 HTML</returns>
    internal static string Inject(string html, string baseHref, string? routePrefix = null)
    {
        var updated = InjectBase(html, baseHref);
        return routePrefix is null ? updated : InjectRoutePrefix(updated, routePrefix);
    }

    /// <summary>
    /// 注入或归一化基址标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">规范基地址</param>
    /// <returns>处理后 HTML</returns>
    private static string InjectBase(string html, string baseHref)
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
    /// 拼出前端基地址
    /// </summary>
    /// <param name="pathBase">宿主请求路径基址，可为空</param>
    /// <param name="prefixBody">不含前导斜杠的前端前缀体</param>
    /// <returns>带前导与尾随斜杠的基地址</returns>
    internal static string BuildBaseHref(string? pathBase, string prefixBody)
    {
        var builder = new StringBuilder((pathBase ?? string.Empty).TrimEnd('/'));
        builder.Append('/');
        if (prefixBody.Length > 0)
        {
            builder.Append(prefixBody).Append('/');
        }

        return builder.ToString();
    }

    /// <summary>
    /// 拼出根槽路由前缀
    /// </summary>
    /// <param name="pathBase">宿主请求路径基址，可为空</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>含请求基址且不带尾斜杠的站内前缀</returns>
    internal static string BuildRoutePrefix(string? pathBase, string routePrefix)
    {
        var builder = new StringBuilder((pathBase ?? string.Empty).TrimEnd('/'));
        var prefix = routePrefix.TrimEnd('/');
        if (prefix.Length > 0 && prefix[0] != '/')
        {
            builder.Append('/');
        }

        builder.Append(prefix);
        return builder.Length == 0 ? "/" : builder.ToString();
    }

    /// <summary>
    /// 读取 HTML 文件并生成注入后的字节
    /// </summary>
    /// <remarks>
    /// 空文件、超大文件、无需注入与读取错误都返回假。
    /// 根槽同时写入基址与路由前缀 meta。
    /// </remarks>
    /// <param name="file">HTML 文件信息</param>
    /// <param name="baseHref">规范基地址</param>
    /// <param name="routePrefix">根槽路由前缀，非根槽为空</param>
    /// <param name="content">注入后的字节，失败时为空数组</param>
    /// <returns>生成了不同的注入内容时返回真</returns>
    internal static bool TryInject(IFileInfo file, string baseHref, string? routePrefix, out byte[] content)
        => TryInject(file, baseHref, routePrefix, null, null, null, out content);

    /// <summary>
    /// 读取 HTML 文件并生成注入与路径改写后的字节
    /// </summary>
    /// <remarks>
    /// 空文件、超大文件、无变化与读取错误都返回假。
    /// 根槽同时写入基址与路由前缀 meta。
    /// 声明根路径改写时同时改写根绝对地址。
    /// </remarks>
    /// <param name="file">HTML 文件信息</param>
    /// <param name="baseHref">规范基地址</param>
    /// <param name="routePrefix">根槽路由前缀，非根槽为空</param>
    /// <param name="targetPrefix">当前挂载前缀，空表示不改写</param>
    /// <param name="routeBasePrefix">平台站内前缀，空表示不跳过站内地址</param>
    /// <param name="rewritePaths">根路径改写声明，空表示不改写</param>
    /// <param name="content">处理后的字节，失败时为空数组</param>
    /// <returns>生成了不同内容时返回真</returns>
    internal static bool TryInject(IFileInfo file, string baseHref, string? routePrefix,
        string? targetPrefix, string? routeBasePrefix, IReadOnlyList<string>? rewritePaths, out byte[] content)
        => TryInject(file, baseHref, routePrefix, targetPrefix, routeBasePrefix, rewritePaths, null, out content);

    /// <summary>
    /// 读取 HTML 文件并生成注入与改写后的字节
    /// </summary>
    /// <remarks>
    /// 空文件、超大文件、无变化与读取错误都返回假。
    /// 声明脚本时同时把脚本片段插入 head 或 body。
    /// </remarks>
    /// <param name="file">HTML 文件信息</param>
    /// <param name="baseHref">规范基地址</param>
    /// <param name="routePrefix">根槽路由前缀，非根槽为空</param>
    /// <param name="targetPrefix">当前挂载前缀，空表示不改写</param>
    /// <param name="routeBasePrefix">平台站内前缀，空表示不跳过站内地址</param>
    /// <param name="rewritePaths">根路径改写声明，空表示不改写</param>
    /// <param name="scripts">要注入的脚本清单，空表示不注入</param>
    /// <param name="content">处理后的字节，失败时为空数组</param>
    /// <returns>生成了不同内容时返回真</returns>
    internal static bool TryInject(IFileInfo file, string baseHref, string? routePrefix,
        string? targetPrefix, string? routeBasePrefix, IReadOnlyList<string>? rewritePaths,
        IReadOnlyList<FurionFrontendScript>? scripts, out byte[] content)
    {
        content = [];
        if (!file.Exists || file.Length is <= 0 or > MaxHtmlBytes)
        {
            return false;
        }

        try
        {
            using var stream = file.CreateReadStream();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            if (memory.Length is <= 0 or > MaxHtmlBytes)
            {
                return false;
            }

            var html = Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
            var injected = Inject(html, baseHref, routePrefix);
            if (rewritePaths is { Count: > 0 } && !string.IsNullOrEmpty(targetPrefix))
            {
                injected = FurionFrontendPathRewriter.RewriteHtml(injected, targetPrefix, routeBasePrefix ?? string.Empty, rewritePaths);
            }

            if (scripts is { Count: > 0 })
            {
                injected = FurionHtmlScriptInjector.Inject(injected, scripts);
            }

            if (ReferenceEquals(injected, html))
            {
                return false;
            }

            content = Encoding.UTF8.GetBytes(injected);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 注入或更新根槽路由前缀 meta
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="routePrefix">根槽路由前缀</param>
    /// <returns>处理后 HTML</returns>
    private static string InjectRoutePrefix(string html, string routePrefix)
    {
        var encoded = HtmlEncoder.Default.Encode(routePrefix);
        foreach (Match tag in MetaTagRegex().Matches(html))
        {
            var name = NameValueRegex().Match(tag.Value);
            if (!name.Success
                || !string.Equals(name.Groups["value"].Value, RoutePrefixMetaName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var content = ContentValueRegex().Match(tag.Value);
            if (!content.Success)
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

                return html[..insertAt] + " content=\"" + encoded + "\"" + html[insertAt..];
            }

            var value = content.Groups["value"];
            if (string.Equals(value.Value, encoded, StringComparison.Ordinal))
            {
                return html;
            }

            var start = tag.Index + value.Index;
            return html[..start] + encoded + html[(start + value.Length)..];
        }

        return InsertAfterBaseTag(html, "<meta name=\"" + RoutePrefixMetaName + "\" content=\"" + encoded + "\">");
    }

    /// <summary>
    /// 插入基址标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="baseHref">规范基地址</param>
    /// <returns>处理后 HTML</returns>
    private static string InsertBaseTag(string html, string baseHref) =>
        InsertAfterBaseTag(html, "<base href=\"" + HtmlEncoder.Default.Encode(baseHref) + "\">");

    /// <summary>
    /// 在基址标签后或文档头部插入标签
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="tag">要插入的标签</param>
    /// <returns>处理后 HTML</returns>
    private static string InsertAfterBaseTag(string html, string tag)
    {
        var baseTag = BaseTagRegex().Match(html);
        if (baseTag.Success)
        {
            return html.Insert(baseTag.Index + baseTag.Length, tag);
        }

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
