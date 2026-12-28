// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端静态内容的根路径改写
/// </summary>
/// <remarks>
/// 只改写命中 <c>frontend.rewritePaths</c> 的根绝对地址。
/// 命中后补当前挂载前缀，相对地址与协议地址保持原样。
/// 脚本内容、样式注释、HTML 文本节点与注释不参与改写。
/// </remarks>
internal static class FurionFrontendPathRewriter
{
    /// <summary>
    /// 可携带地址的 HTML 属性
    /// </summary>
    private static readonly FrozenSet<string> s_urlAttributes = new[]
    {
        "href", "src", "action", "formaction", "poster", "data", "cite", "background"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 地址属性集合的字符跨度查找视图
    /// </summary>
    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> s_urlAttributeLookup =
        s_urlAttributes.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>
    /// 单引号字符
    /// </summary>
    private const char SingleQuote = (char)39;

    /// <summary>
    /// 按声明改写 HTML 中的根绝对地址
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀，已在其下的地址不改写</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    /// <returns>改写后的 HTML，无变化时返回原字符串</returns>
    internal static string RewriteHtml(string html, string targetPrefix, string routeBasePrefix, IReadOnlyList<string> rewritePaths)
    {
        if (string.IsNullOrEmpty(html) || targetPrefix.Length == 0 || rewritePaths.Count == 0)
        {
            return html;
        }

        var edits = new TextEdits();
        var i = 0;
        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0 || lt + 1 >= html.Length)
            {
                break;
            }

            var next = html[lt + 1];
            if (next == '!')
            {
                if (lt + 3 < html.Length
                    && html[lt + 2] == '-'
                    && html[lt + 3] == '-')
                {
                    var commentEnd = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    i = commentEnd < 0 ? html.Length : commentEnd + 3;
                    continue;
                }

                var declarationEnd = html.IndexOf('>', lt + 2);
                i = declarationEnd < 0 ? html.Length : declarationEnd + 1;
                continue;
            }

            if (next is '?' or '/')
            {
                var closeEnd = html.IndexOf('>', lt + 2);
                i = closeEnd < 0 ? html.Length : closeEnd + 1;
                continue;
            }

            if (!IsAsciiLetter(next))
            {
                i = lt + 1;
                continue;
            }

            var nameStart = lt + 1;
            var cursor = nameStart;
            while (cursor < html.Length && IsTagNameChar(html[cursor]))
            {
                cursor++;
            }

            var tagName = html.AsSpan(nameStart, cursor - nameStart);
            var isBase = tagName.Equals("base", StringComparison.OrdinalIgnoreCase);
            var tagEnd = -1;
            while (cursor < html.Length)
            {
                while (cursor < html.Length && char.IsWhiteSpace(html[cursor]))
                {
                    cursor++;
                }

                if (cursor >= html.Length)
                {
                    break;
                }

                var character = html[cursor];
                if (character == '>')
                {
                    tagEnd = cursor;
                    cursor++;
                    break;
                }

                if (character == '/')
                {
                    if (cursor + 1 < html.Length && html[cursor + 1] == '>')
                    {
                        tagEnd = cursor + 1;
                        cursor += 2;
                        break;
                    }

                    cursor++;
                    continue;
                }

                var attributeStart = cursor;
                while (cursor < html.Length
                       && !char.IsWhiteSpace(html[cursor])
                       && html[cursor] is not ('=' or '>' or '/'))
                {
                    cursor++;
                }

                if (cursor == attributeStart)
                {
                    cursor++;
                    continue;
                }

                var attributeName = html.AsSpan(attributeStart, cursor - attributeStart);
                while (cursor < html.Length && char.IsWhiteSpace(html[cursor]))
                {
                    cursor++;
                }

                if (cursor >= html.Length || html[cursor] != '=')
                {
                    continue;
                }

                cursor++;
                while (cursor < html.Length && char.IsWhiteSpace(html[cursor]))
                {
                    cursor++;
                }

                if (cursor >= html.Length)
                {
                    break;
                }

                var quote = html[cursor];
                int valueStart;
                int valueEnd;
                if (quote == '"' || quote == SingleQuote)
                {
                    valueStart = cursor + 1;
                    var closingQuote = html.IndexOf(quote, valueStart);
                    if (closingQuote < 0)
                    {
                        cursor = html.Length;
                        break;
                    }

                    valueEnd = closingQuote;
                    cursor = closingQuote + 1;
                }
                else
                {
                    valueStart = cursor;
                    while (cursor < html.Length && !char.IsWhiteSpace(html[cursor]) && html[cursor] != '>')
                    {
                        cursor++;
                    }

                    valueEnd = cursor;
                }

                RewriteAttribute(html, edits, attributeName, valueStart, valueEnd, isBase,
                    targetPrefix, routeBasePrefix, rewritePaths);
            }

            if (tagEnd < 0)
            {
                break;
            }

            i = cursor;
            if (tagName.Equals("style", StringComparison.OrdinalIgnoreCase))
            {
                var closeStart = FindClosingTag(html, i, tagName);
                if (closeStart < 0)
                {
                    break;
                }

                var body = html[i..closeStart];
                var rewritten = RewriteCss(body, targetPrefix, routeBasePrefix, rewritePaths);
                if (!ReferenceEquals(rewritten, body))
                {
                    edits.Replace(html, i, body.Length, rewritten);
                }

                i = closeStart;
                continue;
            }

            if (IsRawTextTag(tagName))
            {
                var closeStart = FindClosingTag(html, i, tagName);
                i = closeStart < 0 ? html.Length : closeStart;
            }
        }

        return edits.Complete(html);
    }

    /// <summary>
    /// 按声明改写 CSS 中的根绝对地址
    /// </summary>
    /// <param name="css">原 CSS</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀，已在其下的地址不改写</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    /// <returns>改写后的 CSS，无变化时返回原字符串</returns>
    internal static string RewriteCss(string css, string targetPrefix, string routeBasePrefix, IReadOnlyList<string> rewritePaths)
    {
        if (string.IsNullOrEmpty(css) || targetPrefix.Length == 0 || rewritePaths.Count == 0)
        {
            return css;
        }

        var edits = new TextEdits();
        var i = 0;
        while (i < css.Length)
        {
            var character = css[i];
            if (character == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                var commentEnd = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = commentEnd < 0 ? css.Length : commentEnd + 2;
                continue;
            }

            if (character == '"' || character == SingleQuote)
            {
                i = SkipCssString(css, i);
                continue;
            }

            if (character == '@'
                && MatchesCssKeyword(css, i, "@import", out var importEnd))
            {
                var valueStart = importEnd;
                while (valueStart < css.Length && char.IsWhiteSpace(css[valueStart]))
                {
                    valueStart++;
                }

                if (valueStart < css.Length && (css[valueStart] == '"' || css[valueStart] == SingleQuote))
                {
                    var stringEnd = SkipCssString(css, valueStart);
                    if (stringEnd > valueStart + 1 && css[stringEnd - 1] == css[valueStart])
                    {
                        RewriteCssRange(css, edits, valueStart + 1, stringEnd - 1, targetPrefix, routeBasePrefix, rewritePaths);
                    }

                    i = stringEnd;
                    continue;
                }

                i = importEnd;
                continue;
            }

            if (character is 'u' or 'U'
                && MatchesCssKeyword(css, i, "url", out var urlEnd))
            {
                var open = urlEnd;
                while (open < css.Length && char.IsWhiteSpace(css[open]))
                {
                    open++;
                }

                if (open < css.Length && css[open] == '(')
                {
                    i = RewriteCssUrl(css, edits, open + 1, targetPrefix, routeBasePrefix, rewritePaths);
                    continue;
                }
            }

            i++;
        }

        return edits.Complete(css);
    }

    /// <summary>
    /// 按声明改写一段 CSS 中的根绝对地址
    /// </summary>
    /// <param name="css">原 CSS</param>
    /// <param name="edits">待应用的改写</param>
    /// <param name="start">片段起点</param>
    /// <param name="end">片段终点</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    private static void RewriteCssRange(string css, TextEdits edits, int start, int end,
        string targetPrefix, string routeBasePrefix, IReadOnlyList<string> rewritePaths)
    {
        if (end <= start)
        {
            return;
        }

        var value = css.AsSpan(start, end - start);
        var rewritten = RewriteValue(value, targetPrefix, routeBasePrefix, rewritePaths);
        if (rewritten is not null)
        {
            edits.Replace(css, start, end - start, rewritten);
        }
    }

    /// <summary>
    /// 改写在 url 括号内的根绝对地址
    /// </summary>
    /// <param name="css">原 CSS</param>
    /// <param name="edits">待应用的改写</param>
    /// <param name="start">括号后的起始位置</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    /// <returns>括号后的下一个扫描位置</returns>
    private static int RewriteCssUrl(string css, TextEdits edits, int start,
        string targetPrefix, string routeBasePrefix, IReadOnlyList<string> rewritePaths)
    {
        var cursor = start;
        while (cursor < css.Length && char.IsWhiteSpace(css[cursor]))
        {
            cursor++;
        }

        if (cursor >= css.Length)
        {
            return css.Length;
        }

        if (css[cursor] == '"' || css[cursor] == SingleQuote)
        {
            var quote = css[cursor];
            var stringEnd = SkipCssString(css, cursor);
            if (stringEnd <= cursor + 1 || css[stringEnd - 1] != quote)
            {
                return stringEnd;
            }

            RewriteCssRange(css, edits, cursor + 1, stringEnd - 1, targetPrefix, routeBasePrefix, rewritePaths);
            var close = stringEnd;
            while (close < css.Length && char.IsWhiteSpace(css[close]))
            {
                close++;
            }

            return close < css.Length && css[close] == ')' ? close + 1 : stringEnd;
        }

        var closeParen = css.IndexOf(')', cursor);
        if (closeParen < 0)
        {
            return css.Length;
        }

        var valueEnd = closeParen;
        while (valueEnd > cursor && char.IsWhiteSpace(css[valueEnd - 1]))
        {
            valueEnd--;
        }

        RewriteCssRange(css, edits, cursor, valueEnd, targetPrefix, routeBasePrefix, rewritePaths);
        return closeParen + 1;
    }

    /// <summary>
    /// 按声明改写单个属性值
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="edits">待应用的改写</param>
    /// <param name="attributeName">属性名</param>
    /// <param name="valueStart">属性值起点</param>
    /// <param name="valueEnd">属性值终点</param>
    /// <param name="isBase">是否 base 标签</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    private static void RewriteAttribute(string html, TextEdits edits, ReadOnlySpan<char> attributeName,
        int valueStart, int valueEnd, bool isBase,
        string targetPrefix, string routeBasePrefix, IReadOnlyList<string> rewritePaths)
    {
        if (valueEnd <= valueStart || (isBase && attributeName.Equals("href", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var value = html.AsSpan(valueStart, valueEnd - valueStart);
        string? rewritten;
        if (attributeName.Equals("srcset", StringComparison.OrdinalIgnoreCase)
            || attributeName.Equals("imagesrcset", StringComparison.OrdinalIgnoreCase))
        {
            rewritten = RewriteSrcSet(value.ToString(), targetPrefix, routeBasePrefix, rewritePaths);
        }
        else if (attributeName.Equals("style", StringComparison.OrdinalIgnoreCase))
        {
            rewritten = RewriteCss(value.ToString(), targetPrefix, routeBasePrefix, rewritePaths);
        }
        else if (s_urlAttributeLookup.Contains(attributeName))
        {
            rewritten = RewriteValue(value, targetPrefix, routeBasePrefix, rewritePaths);
        }
        else
        {
            return;
        }

        if (rewritten is not null)
        {
            edits.Replace(html, valueStart, valueEnd - valueStart, rewritten);
        }
    }

    /// <summary>
    /// 改写 srcset 候选里的根绝对地址
    /// </summary>
    /// <param name="value">候选清单原文</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    /// <returns>改写后的清单，无变化时为空</returns>
    private static string? RewriteSrcSet(string value, string targetPrefix, string routeBasePrefix,
        IReadOnlyList<string> rewritePaths)
    {
        var edits = new TextEdits();
        var index = 0;
        while (index <= value.Length)
        {
            var candidateEnd = value.IndexOf(',', index);
            if (candidateEnd < 0)
            {
                candidateEnd = value.Length;
            }

            var urlStart = index;
            while (urlStart < candidateEnd && char.IsWhiteSpace(value[urlStart]))
            {
                urlStart++;
            }

            var urlEnd = urlStart;
            while (urlEnd < candidateEnd && !char.IsWhiteSpace(value[urlEnd]))
            {
                urlEnd++;
            }

            if (urlEnd > urlStart)
            {
                var rewritten = RewriteValue(value.AsSpan(urlStart, urlEnd - urlStart),
                    targetPrefix, routeBasePrefix, rewritePaths);
                if (rewritten is not null)
                {
                    edits.Replace(value, urlStart, urlEnd - urlStart, rewritten);
                }
            }

            if (candidateEnd == value.Length)
            {
                break;
            }

            index = candidateEnd + 1;
        }

        return edits.HasEdits ? edits.Complete(value) : null;
    }

    /// <summary>
    /// 改写单个根绝对地址
    /// </summary>
    /// <param name="value">地址原文</param>
    /// <param name="targetPrefix">当前挂载前缀，不带尾斜杠</param>
    /// <param name="routeBasePrefix">平台站内前缀</param>
    /// <param name="rewritePaths">允许改写的根路径前缀声明</param>
    /// <returns>改写后的地址，无需改写时为空</returns>
    private static string? RewriteValue(ReadOnlySpan<char> value, string targetPrefix, string routeBasePrefix,
        IReadOnlyList<string> rewritePaths)
    {
        if (value.IsEmpty || value[0] != '/')
        {
            return null;
        }

        if (value.Length > 1 && (value[1] == '/' || value[1] == '\\'))
        {
            return null;
        }

        var suffixIndex = value.IndexOfAny('?', '#');
        var path = suffixIndex < 0 ? value : value[..suffixIndex];
        if (targetPrefix.Length > 0 && StartsWithSegment(path, targetPrefix))
        {
            return null;
        }

        var routePrefix = routeBasePrefix.TrimEnd('/');
        if (routePrefix.Length > 0 && StartsWithSegment(path, routePrefix))
        {
            return null;
        }

        foreach (var rewritePath in rewritePaths)
        {
            if (rewritePath is { Length: > 0 } && MatchesRewritePath(path, rewritePath))
            {
                return targetPrefix + value.ToString();
            }
        }

        return null;
    }

    /// <summary>
    /// 判断路径是否匹配根路径前缀声明
    /// </summary>
    /// <param name="path">根绝对路径</param>
    /// <param name="rewritePath">根路径前缀声明</param>
    /// <returns>命中时返回真</returns>
    private static bool MatchesRewritePath(ReadOnlySpan<char> path, string rewritePath)
    {
        var prefix = rewritePath.Length > 1 ? rewritePath.AsSpan().TrimEnd('/') : rewritePath.AsSpan();
        if (prefix.Length == 0 || prefix.SequenceEqual("/"))
        {
            return path.Length > 0 && path[0] == '/';
        }

        return StartsWithSegment(path, prefix);
    }

    /// <summary>
    /// 判断路径是否位于指定前缀下
    /// </summary>
    /// <param name="path">完整路径</param>
    /// <param name="prefix">前缀，不带尾斜杠</param>
    /// <returns>相同或以前缀加斜杠开头时返回真</returns>
    private static bool StartsWithSegment(ReadOnlySpan<char> path, ReadOnlySpan<char> prefix)
    {
        if (prefix.Length == 0 || path.Length < prefix.Length)
        {
            return false;
        }

        if (!path[..prefix.Length].Equals(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return path.Length == prefix.Length || path[prefix.Length] == '/';
    }

    /// <summary>
    /// 查找原始文本元素的结束标签起点
    /// </summary>
    /// <param name="html">HTML 文本</param>
    /// <param name="start">内容起点</param>
    /// <param name="tagName">元素名</param>
    /// <returns>结束标签起点，找不到时返回 -1</returns>
    private static int FindClosingTag(string html, int start, ReadOnlySpan<char> tagName)
    {
        var search = start;
        while (search < html.Length)
        {
            var close = html.IndexOf("</", search, StringComparison.Ordinal);
            if (close < 0)
            {
                return -1;
            }

            var nameStart = close + 2;
            if (nameStart + tagName.Length <= html.Length
                && html.AsSpan(nameStart, tagName.Length).Equals(tagName, StringComparison.OrdinalIgnoreCase))
            {
                var boundary = nameStart + tagName.Length;
                if (boundary == html.Length || html[boundary] is '>' or '/' || char.IsWhiteSpace(html[boundary]))
                {
                    return close;
                }
            }

            search = close + 2;
        }

        return -1;
    }

    /// <summary>
    /// 判断元素是否包含不解析标签的原始文本
    /// </summary>
    /// <param name="tagName">元素名</param>
    /// <returns>是原始文本元素时返回真</returns>
    private static bool IsRawTextTag(ReadOnlySpan<char> tagName) =>
        tagName.Equals("script", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("textarea", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("title", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("xmp", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判断 CSS 关键字是否在指定位置且带词边界
    /// </summary>
    /// <param name="css">CSS 文本</param>
    /// <param name="index">关键字起点</param>
    /// <param name="keyword">关键字</param>
    /// <param name="end">关键字结束后的位置</param>
    /// <returns>匹配时返回真</returns>
    private static bool MatchesCssKeyword(string css, int index, string keyword, out int end)
    {
        end = index;
        if (index > 0 && IsCssIdentifierChar(css[index - 1]))
        {
            return false;
        }

        if (index + keyword.Length > css.Length
            || !css.AsSpan(index, keyword.Length).Equals(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        end = index + keyword.Length;
        return end == css.Length || !IsCssIdentifierChar(css[end]);
    }

    /// <summary>
    /// 跳过 CSS 字符串并返回其后的位置
    /// </summary>
    /// <param name="css">CSS 文本</param>
    /// <param name="quoteIndex">起始引号位置</param>
    /// <returns>结束引号后的位置，未闭合时返回文本末尾</returns>
    private static int SkipCssString(string css, int quoteIndex)
    {
        var quote = css[quoteIndex];
        var cursor = quoteIndex + 1;
        while (cursor < css.Length)
        {
            var character = css[cursor];
            if (character == '\\')
            {
                cursor += 2;
                continue;
            }

            if (character == quote)
            {
                return cursor + 1;
            }

            cursor++;
        }

        return css.Length;
    }

    /// <summary>
    /// 判断字符是否可出现在 CSS 标识符里
    /// </summary>
    /// <param name="character">字符</param>
    /// <returns>属于标识符字符时返回真</returns>
    private static bool IsCssIdentifierChar(char character) =>
        char.IsLetterOrDigit(character) || character is '_' or '-';

    /// <summary>
    /// 判断字符是否为 ASCII 字母
    /// </summary>
    /// <param name="character">字符</param>
    /// <returns>是 ASCII 字母时返回真</returns>
    private static bool IsAsciiLetter(char character) =>
        character is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    /// <summary>
    /// 判断字符是否可出现在标签名里
    /// </summary>
    /// <param name="character">字符</param>
    /// <returns>属于标签名字符时返回真</returns>
    private static bool IsTagNameChar(char character) =>
        char.IsLetterOrDigit(character) || character is '-' or '_' or ':';

    /// <summary>
    /// 累积文本局部改写
    /// </summary>
    /// <remarks>
    /// 只记录被替换的区间，未发生改写时返回原字符串。
    /// </remarks>
    private sealed class TextEdits
    {
        /// <summary>
        /// 已复制到输出缓冲区的原文本位置
        /// </summary>
        private int _copied;

        /// <summary>
        /// 改写后的文本缓冲区
        /// </summary>
        private StringBuilder? _builder;

        /// <summary>
        /// 是否发生过改写
        /// </summary>
        public bool HasEdits => _builder is not null;

        /// <summary>
        /// 记录一次区间替换
        /// </summary>
        /// <param name="source">原文本</param>
        /// <param name="start">替换起点</param>
        /// <param name="length">替换长度</param>
        /// <param name="replacement">替换文本</param>
        public void Replace(string source, int start, int length, string replacement)
        {
            _builder ??= new StringBuilder(source.Length + 32);
            _builder.Append(source, _copied, start - _copied);
            _builder.Append(replacement);
            _copied = start + length;
        }

        /// <summary>
        /// 输出最终文本
        /// </summary>
        /// <param name="source">原文本</param>
        /// <returns>改写后的文本，未改写时返回原字符串</returns>
        public string Complete(string source)
        {
            if (_builder is null)
            {
                return source;
            }

            _builder.Append(source, _copied, source.Length - _copied);
            return _builder.ToString();
        }
    }
}
