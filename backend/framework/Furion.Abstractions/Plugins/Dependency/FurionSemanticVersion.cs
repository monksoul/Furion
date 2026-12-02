// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Furion.Plugins.Dependency;

/// <summary>
/// 语义化版本
/// </summary>
/// <remarks>
/// 语义化版本 2.0 的核心子集，形如 1.2.3-beta.1+build.5。
/// 预发布版本低于同号正式版本。
/// 构建元数据不参与优先级比较，也不参与相等判断与哈希。
/// </remarks>
public sealed class FurionSemanticVersion : IComparable<FurionSemanticVersion>, IEquatable<FurionSemanticVersion>
{
    /// <summary>
    /// 主版本号
    /// </summary>
    public int Major { get; }

    /// <summary>
    /// 次版本号
    /// </summary>
    public int Minor { get; }

    /// <summary>
    /// 修订号
    /// </summary>
    public int Patch { get; }

    /// <summary>
    /// 预发布标签
    /// </summary>
    /// <remarks>
    /// 为空表示正式版本。
    /// 点号分隔，如 alpha.1。
    /// </remarks>
    public string? Prerelease { get; }

    /// <summary>
    /// 构建元数据
    /// </summary>
    /// <remarks>
    /// 为空表示没有构建元数据。
    /// 不参与优先级比较，也不参与相等判断与哈希。
    /// </remarks>
    public string? Build { get; }

    /// <summary>
    /// 创建语义化版本
    /// </summary>
    /// <param name="major">主版本号</param>
    /// <param name="minor">次版本号</param>
    /// <param name="patch">修订号</param>
    /// <param name="prerelease">预发布标签，可为空</param>
    /// <param name="build">构建元数据，可为空</param>
    private FurionSemanticVersion(int major, int minor, int patch, string? prerelease, string? build)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Prerelease = prerelease;
        Build = build;
    }

    /// <summary>
    /// 解析语义化版本
    /// </summary>
    /// <remarks>
    /// 不抛异常的解析用 <see cref="TryParse(string, out FurionSemanticVersion)" />。
    /// </remarks>
    /// <param name="text">版本文本，如 1.2.3-beta.1+build.5</param>
    /// <returns>解析出的版本</returns>
    /// <exception cref="ArgumentNullException">文本为 null 时抛出</exception>
    /// <exception cref="ArgumentException">文本为空或只含空白时抛出</exception>
    /// <exception cref="FormatException">文本不符合语义化版本格式时抛出</exception>
    public static FurionSemanticVersion Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return !TryParse(text, out var version)
            ? throw new FormatException($"'{text}' is not a valid semantic version.")
            : version;
    }

    /// <summary>
    /// 尝试解析语义化版本
    /// </summary>
    /// <remarks>
    /// 解析失败返回假，不抛异常。
    /// </remarks>
    /// <param name="text">版本文本，可为空</param>
    /// <param name="version">解析结果，失败时为空</param>
    /// <returns>解析成功返回真</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out FurionSemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var buildIndex = text.IndexOf('+', StringComparison.Ordinal);
        var build = buildIndex >= 0 ? text[(buildIndex + 1)..] : null;
        var coreAndPrerelease = buildIndex >= 0 ? text[..buildIndex] : text;
        var prereleaseIndex = coreAndPrerelease.IndexOf('-', StringComparison.Ordinal);
        var prerelease = prereleaseIndex >= 0 ? coreAndPrerelease[(prereleaseIndex + 1)..] : null;
        var core = prereleaseIndex >= 0 ? coreAndPrerelease[..prereleaseIndex] : coreAndPrerelease;

        var coreParts = core.Split('.');
        if (coreParts.Length != 3 ||
            !TryParseCoreNumber(coreParts[0], out var major) ||
            !TryParseCoreNumber(coreParts[1], out var minor) ||
            !TryParseCoreNumber(coreParts[2], out var patch))
        {
            return false;
        }

        if (prerelease is not null && !IsValidIdentifierSet(prerelease, allowNumericLeadingZeros: false))
        {
            return false;
        }

        if (build is not null && !IsValidIdentifierSet(build, allowNumericLeadingZeros: true))
        {
            return false;
        }

        version = new FurionSemanticVersion(major, minor, patch, prerelease, build);
        return true;
    }

    /// <summary>
    /// 比较两个版本的优先级
    /// </summary>
    /// <remarks>
    /// 参数为空时本版本更大。
    /// 主版本、次版本、修订号与预发布标签都参与比较，构建元数据不参与。
    /// </remarks>
    /// <param name="other">要比较的版本</param>
    /// <returns>小于返回负数，等于返回 0，大于返回正数</returns>
    public int CompareTo(FurionSemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var comparison = Major.CompareTo(other.Major);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = Minor.CompareTo(other.Minor);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = Patch.CompareTo(other.Patch);
        return comparison != 0 ? comparison : ComparePrerelease(Prerelease, other.Prerelease);
    }

    /// <summary>
    /// 比较两个预发布标签
    /// </summary>
    /// <remarks>
    /// 为空表示正式版本，优先级高于任何预发布标签。
    /// </remarks>
    /// <param name="left">左侧标签，可为空</param>
    /// <param name="right">右侧标签，可为空</param>
    /// <returns>小于返回负数，等于返回 0，大于返回正数</returns>
    private static int ComparePrerelease(string? left, string? right)
    {
        if (left is null)
        {
            return right is null ? 0 : 1;
        }

        if (right is null)
        {
            return -1;
        }

        var leftIdentifiers = left.Split('.');
        var rightIdentifiers = right.Split('.');
        var count = Math.Min(leftIdentifiers.Length, rightIdentifiers.Length);
        for (var i = 0; i < count; i++)
        {
            var comparison = CompareIdentifier(leftIdentifiers[i], rightIdentifiers[i]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return leftIdentifiers.Length.CompareTo(rightIdentifiers.Length);
    }

    /// <summary>
    /// 比较两个预发布标识符
    /// </summary>
    /// <param name="left">左侧标识符</param>
    /// <param name="right">右侧标识符</param>
    /// <returns>数字低于非数字，两边都是数字按数值比较，否则按字符顺序比较</returns>
    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = IsNumericIdentifier(left);
        var rightNumeric = IsNumericIdentifier(right);
        return leftNumeric switch
        {
            true when rightNumeric => left.Length != right.Length
                ? left.Length.CompareTo(right.Length)
                : string.CompareOrdinal(left, right),
            true => -1,
            _ => rightNumeric ? 1 : string.CompareOrdinal(left, right)
        };
    }

    /// <summary>
    /// 判断预发布标识符是否为纯数字
    /// </summary>
    /// <param name="value">标识符</param>
    /// <returns>全部为 ASCII 数字返回真</returns>
    private static bool IsNumericIdentifier(string value) =>
        value.Length > 0 && value.All(static character => character is >= '0' and <= '9');

    /// <summary>
    /// 校验点号分隔的标识符集合
    /// </summary>
    /// <param name="text">标识符集合文本</param>
    /// <param name="allowNumericLeadingZeros">纯数字标识符是否允许前导零</param>
    /// <returns>合法返回真</returns>
    private static bool IsValidIdentifierSet(string text, bool allowNumericLeadingZeros)
    {
        if (text.Length == 0)
        {
            return false;
        }

        foreach (var identifier in text.Split('.'))
        {
            if (!IsValidIdentifier(identifier, allowNumericLeadingZeros))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 校验单个标识符
    /// </summary>
    /// <param name="identifier">标识符</param>
    /// <param name="allowNumericLeadingZeros">纯数字标识符是否允许前导零</param>
    /// <returns>合法返回真</returns>
    private static bool IsValidIdentifier(string identifier, bool allowNumericLeadingZeros)
    {
        if (identifier.Length == 0)
        {
            return false;
        }

        var numeric = true;
        foreach (var ch in identifier)
        {
            switch (ch)
            {
                case >= '0' and <= '9':
                    continue;
                case '-':
                case >= 'a' and <= 'z':
                case >= 'A' and <= 'Z':
                    numeric = false;
                    continue;
                default:
                    return false;
            }
        }

        return allowNumericLeadingZeros || !numeric || identifier.Length == 1 || identifier[0] != '0';
    }

    /// <summary>
    /// 把核心版本段解析为数字
    /// </summary>
    /// <remarks>
    /// 不接受前导零。
    /// </remarks>
    /// <param name="text">数字段文本</param>
    /// <param name="value">解析结果，失败时为 0</param>
    /// <returns>解析成功返回真</returns>
    private static bool TryParseCoreNumber(string text, out int value)
    {
        value = 0;
        if (text.Length == 0 || (text.Length > 1 && text[0] == '0') || text.Length > 10)
        {
            return false;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// 判断左侧版本的优先级是否低于右侧
    /// </summary>
    /// <param name="left">左操作数</param>
    /// <param name="right">右操作数</param>
    /// <returns>左侧更低返回真</returns>
    public static bool operator <(FurionSemanticVersion left, FurionSemanticVersion right) => left.CompareTo(right) < 0;

    /// <summary>
    /// 判断左侧版本的优先级是否高于右侧
    /// </summary>
    /// <param name="left">左操作数</param>
    /// <param name="right">右操作数</param>
    /// <returns>左侧更高返回真</returns>
    public static bool operator >(FurionSemanticVersion left, FurionSemanticVersion right) => left.CompareTo(right) > 0;

    /// <summary>
    /// 判断左侧版本的优先级是否低于或等于右侧
    /// </summary>
    /// <param name="left">左操作数</param>
    /// <param name="right">右操作数</param>
    /// <returns>左侧不高于右侧返回真</returns>
    public static bool operator <=(FurionSemanticVersion left, FurionSemanticVersion right) =>
        left.CompareTo(right) <= 0;

    /// <summary>
    /// 判断左侧版本的优先级是否高于或等于右侧
    /// </summary>
    /// <param name="left">左操作数</param>
    /// <param name="right">右操作数</param>
    /// <returns>左侧不低于右侧返回真</returns>
    public static bool operator >=(FurionSemanticVersion left, FurionSemanticVersion right) =>
        left.CompareTo(right) >= 0;

    /// <summary>
    /// 判断两个版本是否相等
    /// </summary>
    /// <remarks>
    /// 两侧都为空视为相等。
    /// </remarks>
    /// <param name="left">左操作数</param>
    /// <param name="right">右操作数</param>
    /// <returns>相等时返回真</returns>
    public static bool operator ==(FurionSemanticVersion? left, FurionSemanticVersion? right) =>
        left?.Equals(right) ?? right is null;

    /// <summary>
    /// 判断两个版本是否不相等
    /// </summary>
    /// <param name="left">左操作数</param>
    /// <param name="right">右操作数</param>
    /// <returns>不相等时返回真</returns>
    public static bool operator !=(FurionSemanticVersion? left, FurionSemanticVersion? right) => !(left == right);

    /// <summary>
    /// 判断两个版本是否相等
    /// </summary>
    /// <remarks>
    /// 比较主版本、次版本、修订号与预发布标签，构建元数据不参与。
    /// 参数为空时返回假。
    /// </remarks>
    /// <param name="other">要比较的版本</param>
    /// <returns>相等时返回真</returns>
    public bool Equals(FurionSemanticVersion? other)
    {
        if (other is null)
        {
            return false;
        }

        return Major == other.Major
               && Minor == other.Minor
               && Patch == other.Patch
               && string.Equals(Prerelease, other.Prerelease, StringComparison.Ordinal);
    }

    /// <summary>
    /// 判断与另一个对象是否相等
    /// </summary>
    /// <param name="obj">要比较的对象</param>
    /// <returns>同为版本且相等时返回真</returns>
    public override bool Equals(object? obj) => Equals(obj as FurionSemanticVersion);

    /// <summary>
    /// 取版本的哈希值
    /// </summary>
    /// <returns>哈希值</returns>
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, Prerelease);

    /// <summary>
    /// 输出版本文本
    /// </summary>
    /// <returns>如 1.2.3-beta.1+build.5 的文本</returns>
    public override string ToString() =>
        $"{Major}.{Minor}.{Patch}{(Prerelease is null ? string.Empty : "-" + Prerelease)}{(Build is null ? string.Empty : "+" + Build)}";
}
