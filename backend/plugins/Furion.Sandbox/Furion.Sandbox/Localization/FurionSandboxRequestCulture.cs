// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;
using System.Globalization;

namespace Furion.Sandbox.Localization;

/// <summary>
/// 管理控制台的请求语言解析
/// </summary>
/// <remarks>
/// 查询串显式指定优先。
/// 非法值忽略并由调用方继续回退。
/// </remarks>
internal static class FurionSandboxRequestCulture
{
    /// <summary>
    /// 显式语言查询参数名
    /// </summary>
    private static readonly string[] s_explicitCultureQueryKeys = ["culture", "ui-culture"];

    /// <summary>
    /// 从查询串读取显式语言
    /// </summary>
    /// <param name="query">查询集合</param>
    /// <returns>第一个合法语言，没有合法值时为空</returns>
    internal static string? ResolveExplicitCulture(IQueryCollection? query)
    {
        if (query is null)
        {
            return null;
        }

        foreach (var key in s_explicitCultureQueryKeys)
        {
            if (!query.TryGetValue(key, out var values))
            {
                continue;
            }

            foreach (var value in values)
            {
                if (TryNormalizeCulture(value, out var culture))
                {
                    return culture;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 校验并规范化语言名
    /// </summary>
    /// <param name="value">原始查询值</param>
    /// <param name="culture">规范化后的语言名</param>
    /// <returns>合法时返回真</returns>
    private static bool TryNormalizeCulture(string? value, out string culture)
    {
        culture = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var candidate = value.Trim();
        if (candidate.Length > 64)
        {
            return false;
        }

        foreach (var character in candidate)
        {
            if (!char.IsAsciiLetter(character) && !char.IsAsciiDigit(character) && character != '-')
            {
                return false;
            }
        }

        if (candidate[0] == '-' || candidate[^1] == '-' || candidate.Contains("--", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            var normalized = CultureInfo.GetCultureInfo(candidate).Name;
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            culture = normalized;
            return true;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// 按 <c>q</c> 值从语言头选首选语言
    /// </summary>
    /// <param name="header"><c>Accept-Language</c> 头</param>
    /// <returns>选中的语言，没有可接受语言时为空</returns>
    internal static string? SelectCultureFromAcceptLanguage(string header)
    {
        var candidates = new List<(string Culture, double Quality)>();
        foreach (var part in header.Split(','))
        {
            var pieces = part.Split(';', StringSplitOptions.TrimEntries);
            var culture = pieces[0];
            if (culture.Length == 0 || string.Equals(culture, "*", StringComparison.Ordinal))
            {
                continue;
            }

            var quality = 1.0;
            foreach (var parameter in pieces.Skip(1))
            {
                if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                    && double.TryParse(parameter[2..], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                {
                    quality = parsed;
                }
            }

            if (quality > 0)
            {
                candidates.Add((culture, quality));
            }
        }

        return candidates.OrderByDescending(static candidate => candidate.Quality).Select(static candidate => candidate.Culture).FirstOrDefault();
    }
}
