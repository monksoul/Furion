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
/// 已在本插件前缀内的不重复前置，绝对地址、协议相对、锚点与脚本地址原样放行。
/// 带 <see cref="FurionLinkBoundary"/> 标记的值按宿主根或目标插件解析。
/// </remarks>
internal static partial class FurionPluginHtmlBoundaryRewriter
{
    /// <summary>
    /// 根视角地址属性匹配
    /// </summary>
    [GeneratedRegex("(?<prefix>\\b(?:href|src|action|poster)\\s*=\\s*\") (?<value>[^\"]*) (?<suffix>\")", RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex RootRelativeAttributeRegex();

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
        if (string.IsNullOrEmpty(html) || !html.Contains('=', StringComparison.Ordinal))
        {
            return html;
        }

        return RootRelativeAttributeRegex().Replace(html, match =>
        {
            var value = match.Groups["value"].Value;
            var rewritten = Resolve(value, routePrefix, pluginPrefix, pathBase);
            return rewritten is null
                ? match.Value
                : match.Groups["prefix"].Value + rewritten + match.Groups["suffix"].Value;
        });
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
