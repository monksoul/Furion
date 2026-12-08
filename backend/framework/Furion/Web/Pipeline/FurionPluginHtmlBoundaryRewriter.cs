// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件 HTML 视图里的出站地址拼接
/// </summary>
/// <remarks>
/// 插件视图的地址按根视角写，响应写出前补插件前缀。
/// 已在本插件前缀内的不重复前置，绝对地址、协议相对与锚点原样放行。
/// 带 <see cref="FurionLinkBoundary" /> 标记的值按宿主根或目标插件解析，脚本内容与注释区不参与改写。
/// </remarks>
internal static partial class FurionPluginHtmlBoundaryRewriter
{
    /// <summary>
    /// 不参与改写的脚本、模板、预格式化内容与注释区
    /// </summary>
    [GeneratedRegex("(?s)(?<open><script\\b[^>]*>)(?<body>.*?)(?<close></script>)|(?<open><template\\b[^>]*>)(?<body>.*?)(?<close></template>)|(?<open><pre\\b[^>]*>)(?<body>.*?)(?<close></pre>)|(?<comment><!--.*?-->)", RegexOptions.IgnoreCase)]
    private static partial Regex ProtectedRegionRegex();

    /// <summary>
    /// 带引号的根视角地址属性匹配
    /// </summary>
    [GeneratedRegex("(?<=\\s)(?<prefix>(?:href|src|action|formaction|poster)\\s*=\\s*)(?<quote>\"|')(?<value>[^\"']*)", RegexOptions.IgnoreCase)]
    private static partial Regex QuotedAttributeRegex();

    /// <summary>
    /// 无引号的根视角地址属性匹配
    /// </summary>
    [GeneratedRegex("(?<=\\s)(?<prefix>(?:href|src|action|formaction|poster)\\s*=\\s*)(?<value>[^\\s\"'>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex UnquotedAttributeRegex();

    /// <summary>
    /// srcset 候选清单匹配
    /// </summary>
    [GeneratedRegex("(?<=\\s)(?<prefix>(?:srcset|imagesrcset)\\s*=\\s*)(?<quote>[\"']?)(?<value>[^\"']*?)\\k<quote>(?=\\s|/?>|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SrcSetAttributeRegex();

    /// <summary>
    /// CSS url 地址匹配
    /// </summary>
    [GeneratedRegex("url\\(\\s*(?<quote>[\"']?)(?<value>[^)\"']*)\\k<quote>\\s*\\)", RegexOptions.IgnoreCase)]
    private static partial Regex CssUrlRegex();

    /// <summary>
    /// 改写插件视图 HTML 里的根视角地址
    /// </summary>
    /// <param name="html">响应 HTML</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="pluginPrefix">本插件公开前缀，含请求基址与插件标识</param>
    /// <param name="pathBase">请求基址</param>
    /// <returns>改写后的 HTML</returns>
    internal static string Rewrite(string html, string routePrefix, string pluginPrefix, string pathBase)
    {
        if (string.IsNullOrEmpty(html) || (!html.Contains('=', StringComparison.Ordinal) && !html.Contains("url(", StringComparison.OrdinalIgnoreCase)))
        {
            return html;
        }

        var protectedRegions = ProtectedRegionRegex().Matches(html);
        if (protectedRegions.Count == 0)
        {
            return RewriteSegment(html, routePrefix, pluginPrefix, pathBase);
        }

        var builder = new StringBuilder(html.Length + 32);
        var position = 0;
        foreach (Match region in protectedRegions)
        {
            _ = builder.Append(RewriteSegment(html[position..region.Index], routePrefix, pluginPrefix, pathBase));
            if (region.Groups["comment"].Success)
            {
                _ = builder.Append(region.Value);
            }
            else
            {
                _ = builder.Append(RewriteSegment(region.Groups["open"].Value, routePrefix, pluginPrefix, pathBase));
                _ = builder.Append(region.Groups["body"].Value);
                _ = builder.Append(region.Groups["close"].Value);
            }

            position = region.Index + region.Length;
        }

        _ = builder.Append(RewriteSegment(html[position..], routePrefix, pluginPrefix, pathBase));
        return builder.ToString();
    }

    /// <summary>
    /// 改写一段不含脚本内容与注释的 HTML
    /// </summary>
    /// <param name="segment">HTML 片段</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="pluginPrefix">本插件公开前缀</param>
    /// <param name="pathBase">请求基址</param>
    /// <returns>改写后的片段</returns>
    private static string RewriteSegment(string segment, string routePrefix, string pluginPrefix, string pathBase)
    {
        if (segment.Length == 0)
        {
            return segment;
        }

        var text = QuotedAttributeRegex().Replace(segment, match =>
        {
            var rewritten = Resolve(match.Groups["value"].Value, routePrefix, pluginPrefix, pathBase);
            return rewritten is null
                ? match.Value
                : match.Groups["prefix"].Value + match.Groups["quote"].Value + rewritten;
        });
        text = UnquotedAttributeRegex().Replace(text, match =>
        {
            var rewritten = Resolve(match.Groups["value"].Value, routePrefix, pluginPrefix, pathBase);
            return rewritten is null
                ? match.Value
                : match.Groups["prefix"].Value + rewritten;
        });
        text = SrcSetAttributeRegex().Replace(text, match =>
        {
            var rewritten = RewriteSrcSet(match.Groups["value"].Value, routePrefix, pluginPrefix, pathBase);
            return rewritten is null
                ? match.Value
                : match.Groups["prefix"].Value + match.Groups["quote"].Value + rewritten + match.Groups["quote"].Value;
        });
        return CssUrlRegex().Replace(text, match =>
        {
            var rewritten = Resolve(match.Groups["value"].Value.Trim(), routePrefix, pluginPrefix, pathBase);
            return rewritten is null
                ? match.Value
                : "url(" + match.Groups["quote"].Value + rewritten + match.Groups["quote"].Value + ")";
        });
    }

    /// <summary>
    /// 改写 srcset 候选清单
    /// </summary>
    /// <param name="value">候选清单原文</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="pluginPrefix">本插件公开前缀</param>
    /// <param name="pathBase">请求基址</param>
    /// <returns>改写后的清单，无需改写时为空</returns>
    private static string? RewriteSrcSet(string value, string routePrefix, string pluginPrefix, string pathBase)
    {
        var candidates = value.Split(',');
        var changed = false;
        for (var index = 0; index < candidates.Length; index++)
        {
            var candidate = candidates[index].Trim();
            if (candidate.Length == 0)
            {
                continue;
            }

            var separator = candidate.IndexOf(' ', StringComparison.Ordinal);
            var url = separator < 0 ? candidate : candidate[..separator];
            var descriptor = separator < 0 ? string.Empty : candidate[separator..];
            var rewritten = Resolve(url, routePrefix, pluginPrefix, pathBase);
            if (rewritten is not null)
            {
                candidates[index] = rewritten + descriptor;
                changed = true;
            }
        }

        return changed ? string.Join(", ", candidates) : null;
    }

    /// <summary>
    /// 解析单个属性值
    /// </summary>
    /// <param name="value">属性值</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="pluginPrefix">本插件公开前缀</param>
    /// <param name="pathBase">请求基址</param>
    /// <returns>改写后的值，无需改写时为空</returns>
    private static string? Resolve(string value, string routePrefix, string pluginPrefix, string pathBase)
    {
        if (value.Length == 0)
        {
            return null;
        }

        if (value[0] != '/' && !value.StartsWith(FurionLinkBoundary.HostRootScheme, StringComparison.Ordinal)
            && !value.StartsWith(FurionLinkBoundary.PluginScheme, StringComparison.Ordinal))
        {
            return null;
        }

        if (FurionLinkBoundary.TryParse(value, out var isHostRoot, out var targetPluginId, out var boundaryPath))
        {
            return isHostRoot
                ? pathBase + boundaryPath
                : pathBase + routePrefix.TrimEnd('/') + "/" + targetPluginId + boundaryPath;
        }

        if (value.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        if (value.StartsWith(pluginPrefix + "/", StringComparison.OrdinalIgnoreCase)
            || value.Equals(pluginPrefix, StringComparison.OrdinalIgnoreCase)
            || value.StartsWith(routePrefix.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)
            || value.Equals(routePrefix.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return pluginPrefix + value;
    }
}
