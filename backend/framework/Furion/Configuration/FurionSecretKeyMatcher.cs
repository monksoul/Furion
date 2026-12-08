// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 配置键名机密与受保护的判定
/// </summary>
/// <remarks>
/// 长标记词不区分大小写，包含即命中。
/// 短标记词按词边界命中，全大写出现在键尾时也命中。
/// </remarks>
internal static class FurionSecretKeyMatcher
{
    /// <summary>
    /// 按键名判断是否为受保护键
    /// </summary>
    /// <remarks>
    /// 命中受保护标记词，或落在受保护的配置节/键前缀下，都视为受保护键。
    /// </remarks>
    /// <param name="key">配置键全路径</param>
    /// <returns>键名命中受保护标记词或前缀返回真</returns>
    /// <exception cref="ArgumentNullException">键为空时抛出</exception>
    public static bool IsProtected(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return FurionDefaults.ProtectedConfigurationKeyMarkers
            .Any(marker => key.Contains(marker, StringComparison.OrdinalIgnoreCase))
            || FurionDefaults.ProtectedConfigurationKeyPrefixes
                .Any(prefix => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && (key.Length == prefix.Length || key[prefix.Length] == ':'));
    }

    /// <summary>
    /// 按词边界匹配的短标记词最大长度
    /// </summary>
    private const int BoundaryMarkerMaximumLength = 3;

    /// <summary>
    /// 按键名判断是否为机密键
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <returns>键名命中机密标记词返回真</returns>
    /// <exception cref="ArgumentNullException">键为空时抛出</exception>
    public static bool IsSecret(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return FurionDefaults.SecretConfigurationKeyMarkers.Any(marker =>
            marker.Length <= BoundaryMarkerMaximumLength
                ? ContainsBoundaryMarker(key, marker) || EndsWithUppercaseMarker(key, marker)
                : key.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 判断键名是否在词边界上包含短标记词
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="marker">短标记词</param>
    /// <returns>在词边界上命中返回真</returns>
    private static bool ContainsBoundaryMarker(string key, string marker)
    {
        var searchFrom = 0;
        while (searchFrom < key.Length)
        {
            var index = key.IndexOf(marker, searchFrom, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return false;
            }

            if (IsMarkerStartBoundary(key, index) && IsMarkerEndBoundary(key, index + marker.Length))
            {
                return true;
            }

            searchFrom = index + 1;
        }

        return false;
    }

    /// <summary>
    /// 判断键名是否以全大写形式的短标记词结尾
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="marker">短标记词</param>
    /// <returns>键名以大写标记词结尾返回真</returns>
    private static bool EndsWithUppercaseMarker(string key, string marker)
    {
        if (key.Length <= marker.Length || !key.EndsWith(marker, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var suffix = key.AsSpan(key.Length - marker.Length);
        return suffix.SequenceEqual(marker.ToUpperInvariant());
    }

    /// <summary>
    /// 判断标记词起点是否落在词边界
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="index">标记词起点下标</param>
    /// <returns>落在词边界返回真</returns>
    private static bool IsMarkerStartBoundary(string key, int index)
    {
        if (index == 0 || !char.IsLetterOrDigit(key[index - 1]))
        {
            return true;
        }

        return char.IsUpper(key[index]) && char.IsLower(key[index - 1]);
    }

    /// <summary>
    /// 判断标记词终点是否落在词边界
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="end">标记词结束后的下标</param>
    /// <returns>落在词边界返回真</returns>
    private static bool IsMarkerEndBoundary(string key, int end)
    {
        if (end >= key.Length || !char.IsLetterOrDigit(key[end]))
        {
            return true;
        }

        return char.IsUpper(key[end]) || char.IsDigit(key[end]);
    }
}
