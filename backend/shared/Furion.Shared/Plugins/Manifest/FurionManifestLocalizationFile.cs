// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 清单多语言覆盖文件的命名规则
/// </summary>
/// <remarks>
/// 文件名形如 furion-plugin.文化名.json，与基清单同层。
/// 拼接、枚举与识别文件名都用本类型，调用方不要自己拼字符串或截取文件名。
/// </remarks>
internal static class FurionManifestLocalizationFile
{
    /// <summary>
    /// 覆盖文件扩展名
    /// </summary>
    private const string Extension = ".json";

    /// <summary>
    /// 枚举覆盖文件的通配模式
    /// </summary>
    public static readonly string SearchPattern = FurionDefaults.ManifestLocalizationPrefix + "*" + Extension;

    /// <summary>
    /// 按文化名拼出覆盖文件名
    /// </summary>
    /// <param name="culture">文化名，如 zh-Hans</param>
    /// <returns>覆盖文件名</returns>
    public static string Name(string culture) => FurionDefaults.ManifestLocalizationPrefix + culture + Extension;

    /// <summary>
    /// 识别覆盖文件名并取出文化名
    /// </summary>
    /// <remarks>
    /// 基清单文件名不是覆盖文件，返回假。
    /// </remarks>
    /// <param name="name">文件名，不含目录</param>
    /// <param name="culture">识别出的文化名，不是覆盖文件时为空串</param>
    /// <returns>是覆盖文件返回真</returns>
    public static bool TryParse(string name, out string culture)
    {
        culture = string.Empty;
        if (name.Equals(FurionDefaults.ManifestFileName, StringComparison.OrdinalIgnoreCase)
            || !name.StartsWith(FurionDefaults.ManifestLocalizationPrefix, StringComparison.OrdinalIgnoreCase)
            || !name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var cultureLength = name.Length - FurionDefaults.ManifestLocalizationPrefix.Length - Extension.Length;
        if (cultureLength <= 0)
        {
            return false;
        }

        culture = name.Substring(FurionDefaults.ManifestLocalizationPrefix.Length, cultureLength);
        return true;
    }
}
