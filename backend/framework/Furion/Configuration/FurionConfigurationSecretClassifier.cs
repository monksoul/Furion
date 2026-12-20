// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 配置项的机密判定
/// </summary>
/// <remarks>
/// 键名标记词、运行时显式标记与值形态三者任一命中即判为机密。
/// </remarks>
internal static class FurionConfigurationSecretClassifier
{
    /// <summary>
    /// 常见凭据前缀
    /// </summary>
    private static readonly string[] s_secretValuePrefixes = ["sk-", "ghp_", "github_pat_", "xoxb-", "AKIA", "AIza"];

    /// <summary>
    /// 连接串中的凭据标记
    /// </summary>
    private static readonly string[] s_connectionStringMarkers =
    [
        "password=", "pwd=", "passwd=", "secret=", "client_secret=",
        "api_key=", "apikey=", "accountkey=", "sharedaccesskey=", "token="
    ];

    /// <summary>
    /// 判断配置项是否为机密
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="value">配置值，可为空</param>
    /// <param name="markedSecret">运行时是否显式标记为机密</param>
    /// <returns>判为机密返回真</returns>
    /// <exception cref="ArgumentNullException">配置键为空时抛出</exception>
    public static bool IsSecret(string key, string? value, bool markedSecret)
    {
        ArgumentNullException.ThrowIfNull(key);
        return markedSecret || FurionConfigurationProvider.IsSecretKey(key) || LooksLikeSensitiveValue(value);
    }

    /// <summary>
    /// 判断配置值是否具有凭据特征
    /// </summary>
    /// <param name="value">配置值</param>
    /// <returns>值具有凭据特征时为真</returns>
    private static bool LooksLikeSensitiveValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.UserInfo))
        {
            return true;
        }

        if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && value.Length > 20)
        {
            return true;
        }

        if (value.StartsWith("eyJ", StringComparison.Ordinal) && value.Count(static character => character == '.') == 2)
        {
            return true;
        }

        if (value.StartsWith("-----BEGIN", StringComparison.Ordinal) &&
            value.Contains("PRIVATE KEY-----", StringComparison.Ordinal))
        {
            return true;
        }

        ReadOnlySpan<string> secretValuePrefixes = s_secretValuePrefixes;
        foreach (var prefix in secretValuePrefixes)
        {
            if (value.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        ReadOnlySpan<string> connectionStringMarkers = s_connectionStringMarkers;
        foreach (var marker in connectionStringMarkers)
        {
            if (value.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
