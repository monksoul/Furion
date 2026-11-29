// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 路由模板规范化
/// </summary>
/// <remarks>
/// 忽略参数名与大小写差异，约束、默认值与可选标记保留。
/// </remarks>
internal static class FurionRouteTemplateNormalizer
{
    /// <summary>
    /// 规范化路由模板
    /// </summary>
    /// <param name="template">路由模板</param>
    /// <returns>规范化后的模板，输入为空时返回空串</returns>
    public static string Normalize(string? template)
    {
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        var text = template.AsSpan().Trim('/');
        var builder = new StringBuilder(text.Length + 4);
        var inParameter = false;
        var parameterNameSkipped = false;
        var skipCatchAllName = false;
        var starEmitted = false;
        foreach (var character in text)
        {
            if (character == '{')
            {
                inParameter = true;
                parameterNameSkipped = false;
                skipCatchAllName = false;
                starEmitted = false;
                builder.Append('{');
                continue;
            }

            if (character == '}')
            {
                inParameter = false;
                builder.Append('}');
                continue;
            }

            if (!inParameter)
            {
                if (character == '/' && (builder.Length == 0 || builder[^1] == '/'))
                {
                    continue;
                }

                builder.Append(char.ToLowerInvariant(character));
                continue;
            }

            if (character == '*')
            {
                if (!starEmitted || skipCatchAllName)
                {
                    builder.Append('*');
                    starEmitted = true;
                }

                parameterNameSkipped = true;
                skipCatchAllName = true;
                continue;
            }

            if (!parameterNameSkipped)
            {
                if (character is ':' or '=' or '?')
                {
                    parameterNameSkipped = true;
                    if (!starEmitted)
                    {
                        builder.Append('*');
                    }

                    builder.Append(character);
                }

                continue;
            }

            if (skipCatchAllName)
            {
                if (character is ':' or '=' or '?')
                {
                    if (!starEmitted)
                    {
                        builder.Append('*');
                    }

                    builder.Append(character);
                    skipCatchAllName = false;
                }

                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
