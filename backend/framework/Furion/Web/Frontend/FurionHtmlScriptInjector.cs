// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端 HTML 的脚本片段注入
/// </summary>
/// <remarks>
/// 按位置把片段插入 head 或 body 结束标签前。
/// 页面有 CSP meta 时把注入脚本的哈希与外部地址补充进对应指令。
/// 注释与脚本内容里的标签不参与插入点定位。
/// </remarks>
internal static partial class FurionHtmlScriptInjector
{
    /// <summary>
    /// 向 HTML 插入脚本片段
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="scripts">要插入的脚本清单</param>
    /// <returns>插入后的 HTML，无片段时返回原字符串</returns>
    internal static string Inject(string html, IReadOnlyList<FurionFrontendScript> scripts)
    {
        if (string.IsNullOrEmpty(html) || scripts.Count == 0)
        {
            return html;
        }

        var head = new StringBuilder();
        var body = new StringBuilder();
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            if (string.IsNullOrEmpty(script.Content))
            {
                continue;
            }

            CollectRequirements(script.Content, hashes, origins);
            if (script.Placement is FurionFrontendScriptPlacement.Body)
            {
                _ = body.Append(script.Content);
            }
            else
            {
                _ = head.Append(script.Content);
            }
        }

        if (head.Length == 0 && body.Length == 0)
        {
            return html;
        }

        var result = ExtendContentSecurityPolicy(html, hashes, origins);
        if (body.Length > 0)
        {
            var bodyIndex = FindClosingTag(result, "body");
            result = bodyIndex >= 0 ? result.Insert(bodyIndex, body.ToString()) : result + body;
        }

        if (head.Length > 0)
        {
            var headIndex = FindClosingTag(result, "head");
            if (headIndex >= 0)
            {
                result = result.Insert(headIndex, head.ToString());
            }
            else
            {
                var openEnd = FindOpeningTagEnd(result, "head");
                result = openEnd >= 0 ? result.Insert(openEnd + 1, head.ToString()) : head + result;
            }
        }

        return result;
    }

    /// <summary>
    /// 收集脚本片段的哈希与外部地址来源
    /// </summary>
    /// <param name="content">脚本片段</param>
    /// <param name="hashes">内联脚本哈希集合</param>
    /// <param name="origins">外部地址来源集合</param>
    private static void CollectRequirements(string content, HashSet<string> hashes, HashSet<string> origins)
    {
        foreach (Match script in ScriptElementRegex().Matches(content))
        {
            var body = script.Groups["body"].Value;
            if (!string.IsNullOrWhiteSpace(body))
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(body));
                _ = hashes.Add("'sha256-" + Convert.ToBase64String(hash) + "'");
            }

            foreach (Match source in ScriptSourceRegex().Matches(script.Groups["attributes"].Value))
            {
                AddOrigin(source.Groups["url"].Value, origins);
            }
        }

        AddOrigins(content, origins);
    }

    /// <summary>
    /// 从文本里收集绝对 HTTP 地址来源
    /// </summary>
    /// <param name="text">待扫描文本</param>
    /// <param name="origins">外部地址来源集合</param>
    private static void AddOrigins(string text, HashSet<string> origins)
    {
        var index = 0;
        while (index < text.Length)
        {
            var http = text.IndexOf("http://", index, StringComparison.OrdinalIgnoreCase);
            var https = text.IndexOf("https://", index, StringComparison.OrdinalIgnoreCase);
            var start = http < 0 ? https : https < 0 ? http : Math.Min(http, https);
            if (start < 0)
            {
                return;
            }

            var end = start;
            while (end < text.Length && !IsUrlTerminator(text[end]))
            {
                end++;
            }

            AddOrigin(text[start..end], origins);
            index = Math.Max(end, start + 1);
        }
    }

    /// <summary>
    /// 判断字符是否结束一段地址
    /// </summary>
    /// <param name="value">待判断字符</param>
    /// <returns>结束地址时返回真</returns>
    private static bool IsUrlTerminator(char value) =>
        char.IsWhiteSpace(value) || value is '"' or '<' or '>' or '(' or ')' or ',' or ';' or '\\' || value == (char)39;

    /// <summary>
    /// 把一条地址解析成来源并加入集合
    /// </summary>
    /// <param name="url">地址文本</param>
    /// <param name="origins">外部地址来源集合</param>
    private static void AddOrigin(string url, HashSet<string> origins)
    {
        var trimmed = url.Trim().TrimEnd('.', ',', ';');
        if (trimmed.Length == 0)
        {
            return;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            trimmed = "https:" + trimmed;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https")
        {
            _ = origins.Add(uri.GetLeftPart(UriPartial.Authority));
        }
    }

    /// <summary>
    /// 扩展页面 CSP meta 的脚本相关指令
    /// </summary>
    /// <param name="html">原 HTML</param>
    /// <param name="hashes">内联脚本哈希集合</param>
    /// <param name="origins">外部地址来源集合</param>
    /// <returns>更新 CSP meta 后的 HTML，没有可更新项时返回原字符串</returns>
    private static string ExtendContentSecurityPolicy(string html, HashSet<string> hashes, HashSet<string> origins)
    {
        if (hashes.Count == 0 && origins.Count == 0)
        {
            return html;
        }

        if (!html.Contains("Content-Security-Policy", StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        var matches = MetaTagRegex().Matches(html);
        if (matches.Count == 0)
        {
            return html;
        }

        var builder = new StringBuilder(html.Length + 128);
        var position = 0;
        var changed = false;
        foreach (Match meta in matches)
        {
            var equiv = HttpEquivValueRegex().Match(meta.Value);
            if (!equiv.Success
                || !equiv.Groups["value"].Value.Trim().Equals("Content-Security-Policy", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var content = ContentAttributeRegex().Match(meta.Value);
            if (!content.Success)
            {
                continue;
            }

            var policy = content.Groups["dq"].Success
                ? content.Groups["dq"].Value
                : content.Groups["sq"].Success
                    ? content.Groups["sq"].Value
                    : content.Groups["uq"].Value;
            var updated = ExtendPolicy(policy, hashes, origins);
            if (string.Equals(updated, policy, StringComparison.Ordinal))
            {
                continue;
            }

            var encoded = updated.Replace("\"", "&quot;", StringComparison.Ordinal);
            var replacement = " content=\"" + encoded + "\"";
            var newTag = ContentAttributeRegex().Replace(meta.Value, _ => replacement);
            _ = builder.Append(html, position, meta.Index - position);
            _ = builder.Append(newTag);
            position = meta.Index + meta.Length;
            changed = true;
        }

        if (!changed)
        {
            return html;
        }

        _ = builder.Append(html, position, html.Length - position);
        return builder.ToString();
    }

    /// <summary>
    /// 扩展一份 CSP 策略文本
    /// </summary>
    /// <param name="policy">策略文本</param>
    /// <param name="hashes">内联脚本哈希集合</param>
    /// <param name="origins">外部地址来源集合</param>
    /// <returns>扩展后的策略文本，无变化时返回原字符串</returns>
    private static string ExtendPolicy(string policy, HashSet<string> hashes, HashSet<string> origins)
    {
        var directives = new List<Directive>();
        foreach (var part in policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (tokens.Length == 0)
            {
                continue;
            }

            directives.Add(new Directive(tokens[0], [.. tokens.Skip(1)]));
        }

        if (directives.Count == 0)
        {
            return policy;
        }

        var originTokens = origins.OrderBy(static origin => origin, StringComparer.Ordinal).ToList();
        var scriptTokens = new List<string>(hashes.Count + originTokens.Count);
        scriptTokens.AddRange(hashes.OrderBy(static hash => hash, StringComparer.Ordinal));
        scriptTokens.AddRange(originTokens);
        var changed = false;
        changed |= ExtendDirective(directives, "script-src", scriptTokens);
        changed |= ExtendDirective(directives, "connect-src", originTokens);
        changed |= ExtendDirective(directives, "img-src", originTokens);
        if (!changed)
        {
            return policy;
        }

        return string.Join("; ", directives.Select(static directive =>
            directive.Tokens.Count == 0
                ? directive.Name
                : directive.Name + " " + string.Join(" ", directive.Tokens)));
    }

    /// <summary>
    /// 扩展一条 CSP 指令
    /// </summary>
    /// <param name="directives">全部指令</param>
    /// <param name="name">指令名</param>
    /// <param name="additions">要补充的取值</param>
    /// <returns>策略发生变化时返回真</returns>
    private static bool ExtendDirective(List<Directive> directives, string name, List<string> additions)
    {
        if (additions.Count == 0)
        {
            return false;
        }

        var matched = false;
        var changed = false;
        foreach (var directive in directives)
        {
            if (!string.Equals(directive.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matched = true;
            foreach (var addition in additions)
            {
                if (!directive.Tokens.Contains(addition, StringComparer.Ordinal))
                {
                    directive.Tokens.Add(addition);
                    changed = true;
                }
            }
        }

        if (matched)
        {
            return changed;
        }

        var fallback = directives.FirstOrDefault(static directive =>
            string.Equals(directive.Name, "default-src", StringComparison.OrdinalIgnoreCase));
        if (fallback is null)
        {
            return false;
        }

        var tokens = new List<string>(fallback.Tokens);
        foreach (var addition in additions)
        {
            if (!tokens.Contains(addition, StringComparer.Ordinal))
            {
                tokens.Add(addition);
            }
        }

        directives.Add(new Directive(name, tokens));
        return true;
    }

    /// <summary>
    /// 查找成对标签的关闭标签起点
    /// </summary>
    /// <param name="html">HTML 文本</param>
    /// <param name="tagName">目标标签名</param>
    /// <returns>关闭标签起点下标，未找到时返回负一</returns>
    private static int FindClosingTag(string html, string tagName)
    {
        var index = 0;
        while (index < html.Length)
        {
            var lt = html.IndexOf('<', index);
            if (lt < 0 || lt + 1 >= html.Length)
            {
                return -1;
            }

            var next = html[lt + 1];
            if (next == '!')
            {
                if (lt + 3 < html.Length && html[lt + 2] == '-' && html[lt + 3] == '-')
                {
                    var commentEnd = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    if (commentEnd < 0)
                    {
                        return -1;
                    }

                    index = commentEnd + 3;
                    continue;
                }

                var declarationEnd = html.IndexOf('>', lt + 2);
                if (declarationEnd < 0)
                {
                    return -1;
                }

                index = declarationEnd + 1;
                continue;
            }

            if (next == '?')
            {
                var processingEnd = html.IndexOf('>', lt + 2);
                if (processingEnd < 0)
                {
                    return -1;
                }

                index = processingEnd + 1;
                continue;
            }

            if (next == '/')
            {
                var nameStart = lt + 2;
                var nameEnd = nameStart;
                while (nameEnd < html.Length && IsTagNameChar(html[nameEnd]))
                {
                    nameEnd++;
                }

                if (html.AsSpan(nameStart, nameEnd - nameStart).Equals(tagName.AsSpan(), StringComparison.OrdinalIgnoreCase))
                {
                    return lt;
                }

                var closeEnd = html.IndexOf('>', nameEnd);
                if (closeEnd < 0)
                {
                    return -1;
                }

                index = closeEnd + 1;
                continue;
            }

            if (!IsAsciiLetter(next))
            {
                index = lt + 1;
                continue;
            }

            var tagNameEnd = lt + 1;
            while (tagNameEnd < html.Length && IsTagNameChar(html[tagNameEnd]))
            {
                tagNameEnd++;
            }

            var name = html.AsSpan(lt + 1, tagNameEnd - lt - 1);
            var tagEnd = FindTagEnd(html, tagNameEnd);
            if (tagEnd < 0)
            {
                return -1;
            }

            index = tagEnd + 1;
            if (IsRawTextTag(name))
            {
                var closeStart = FindRawTextEnd(html, index, name);
                if (closeStart < 0)
                {
                    return -1;
                }

                index = closeStart;
            }
        }

        return -1;
    }

    /// <summary>
    /// 查找开始标签的结束位置
    /// </summary>
    /// <param name="html">HTML 文本</param>
    /// <param name="tagName">标签名</param>
    /// <returns>开始标签右尖括号下标，未找到时返回负一</returns>
    private static int FindOpeningTagEnd(string html, string tagName)
    {
        var index = 0;
        var pattern = "<" + tagName;
        while (index < html.Length)
        {
            var lt = html.IndexOf(pattern, index, StringComparison.OrdinalIgnoreCase);
            if (lt < 0 || lt + pattern.Length >= html.Length)
            {
                return -1;
            }

            var after = html[lt + pattern.Length];
            if (after is not ('>' or '/' or '\t' or '\n' or '\r' or ' '))
            {
                index = lt + 1;
                continue;
            }

            return FindTagEnd(html, lt + pattern.Length);
        }

        return -1;
    }

    /// <summary>
    /// 查找原始文本标签的关闭标签起点
    /// </summary>
    /// <param name="html">HTML 文本</param>
    /// <param name="start">搜索起点</param>
    /// <param name="tagName">标签名</param>
    /// <returns>关闭标签起点下标，未找到时返回负一</returns>
    private static int FindRawTextEnd(string html, int start, ReadOnlySpan<char> tagName) =>
        html.IndexOf("</" + tagName.ToString(), start, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 从起始位置找到标签的右尖括号
    /// </summary>
    /// <param name="html">HTML 文本</param>
    /// <param name="start">起始位置</param>
    /// <returns>右尖括号下标，未闭合时返回负一</returns>
    private static int FindTagEnd(string html, int start)
    {
        var quote = '\0';
        for (var index = start; index < html.Length; index++)
        {
            var value = html[index];
            if (quote != '\0')
            {
                if (value == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (value is '"' || value == (char)39)
            {
                quote = value;
                continue;
            }

            if (value == '>')
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// 判断标签是否为原始文本元素
    /// </summary>
    /// <param name="name">标签名</param>
    /// <returns>是原始文本元素时返回真</returns>
    private static bool IsRawTextTag(ReadOnlySpan<char> name) =>
        name.Equals("script".AsSpan(), StringComparison.OrdinalIgnoreCase)
        || name.Equals("style".AsSpan(), StringComparison.OrdinalIgnoreCase)
        || name.Equals("textarea".AsSpan(), StringComparison.OrdinalIgnoreCase)
        || name.Equals("title".AsSpan(), StringComparison.OrdinalIgnoreCase)
        || name.Equals("xmp".AsSpan(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判断字符是否为 ASCII 字母
    /// </summary>
    /// <param name="value">待判断字符</param>
    /// <returns>是字母时返回真</returns>
    private static bool IsAsciiLetter(char value) => value is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    /// <summary>
    /// 判断字符是否可出现在标签名中
    /// </summary>
    /// <param name="value">待判断字符</param>
    /// <returns>可出现在标签名中时返回真</returns>
    private static bool IsTagNameChar(char value) => IsAsciiLetter(value) || char.IsAsciiDigit(value) || value is '-' or '_';

    /// <summary>
    /// meta 标签
    /// </summary>
    [GeneratedRegex(@"<meta\b(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaTagRegex();

    /// <summary>
    /// meta 标签的 http-equiv 值
    /// </summary>
    [GeneratedRegex(@"\s+http-equiv\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s/>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex HttpEquivValueRegex();

    /// <summary>
    /// meta 标签的 content 属性
    /// </summary>
    [GeneratedRegex(@"\s+content\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<uq>[^\s/>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex ContentAttributeRegex();

    /// <summary>
    /// 脚本元素
    /// </summary>
    [GeneratedRegex(@"<script\b(?<attributes>[^>]*)>(?<body>.*?)</script\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptElementRegex();

    /// <summary>
    /// 脚本元素的 src 属性
    /// </summary>
    [GeneratedRegex(@"\bsrc\s*=\s*(?:""(?<url>[^""]*)""|'(?<url>[^']*)'|(?<url>[^\s>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptSourceRegex();

    /// <summary>
    /// CSP 指令
    /// </summary>
    /// <param name="name">指令名</param>
    /// <param name="tokens">指令取值</param>
    private sealed class Directive(string name, List<string> tokens)
    {
        /// <summary>
        /// 指令名
        /// </summary>
        public string Name { get; } = name;

        /// <summary>
        /// 指令取值
        /// </summary>
        public List<string> Tokens { get; } = tokens;
    }
}
