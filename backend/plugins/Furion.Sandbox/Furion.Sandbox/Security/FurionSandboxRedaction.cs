// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Sandbox.Security;

/// <summary>
/// 管理面回显的敏感数据脱敏
/// </summary>
/// <remarks>
/// 回显文本里的 Authorization 头、Bearer 令牌、口令与密钥键值替换为 <c>[redacted]</c>。
/// </remarks>
internal static partial class FurionSandboxRedaction
{
    /// <summary>
    /// 敏感值占位
    /// </summary>
    private const string Placeholder = "[redacted]";

    /// <summary>
    /// Bearer 令牌的模式
    /// </summary>
    /// <returns>Bearer 令牌正则</returns>
    [GeneratedRegex(@"\b(?<scheme>Bearer)\s+[A-Za-z0-9\-._~+/]{8,}=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BearerToken();

    /// <summary>
    /// 敏感键值对的模式
    /// </summary>
    /// <returns>敏感键值正则</returns>
    [GeneratedRegex("(?<key>\"?(?:authorization|password|passwd|pwd|secret|client[_-]?secret|api[_-]?key|access[_-]?token|refresh[_-]?token|token|credential|credentials)\"?\\s*[:=]\\s*)(?:\"[^\"]*\"|'[^']*'|[^\\s,;&}]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SensitiveKeyValue();

    /// <summary>
    /// 脱敏文本
    /// </summary>
    /// <remarks>
    /// 空文本原样返回，结构不变，只替换敏感值。
    /// 匹配超时时整条返回 <c>[redacted]</c>，不回显未脱敏文本。
    /// </remarks>
    /// <param name="text">待回显文本</param>
    /// <returns>脱敏后的文本</returns>
    public static string? Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        try
        {
            var redacted = BearerToken().Replace(text, "${scheme} " + Placeholder);
            return SensitiveKeyValue().Replace(redacted, "${key}" + Placeholder);
        }
        catch (RegexMatchTimeoutException)
        {
            return Placeholder;
        }
    }
}
