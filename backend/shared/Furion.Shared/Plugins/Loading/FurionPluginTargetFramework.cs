// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Loading;

/// <summary>
/// 插件目标框架兼容裁决
/// </summary>
/// <remarks>
/// 目标框架指程序集编译时面向的 .NET 版本，目录名形如 net11.0 或 netstandard2.1。
/// 选择顺序是宿主目标框架优先，其次是 netstandard。
/// 主版本高于宿主的目标框架判为不兼容。
/// </remarks>
internal static class FurionPluginTargetFramework
{
    /// <summary>
    /// 可移植目标框架的目录前缀
    /// </summary>
    /// <remarks>
    /// 可移植目标框架指 netstandard，多种 .NET 实现都能加载。
    /// </remarks>
    private const string PortablePrefix = "netstandard";

    /// <summary>
    /// 目标框架目录前缀
    /// </summary>
    private const string TargetFrameworkPrefix = "net";

    /// <summary>
    /// 解析宿主运行时的目标框架目录名
    /// </summary>
    /// <remarks>
    /// 无法解析时兼容性判定按放行处理。
    /// </remarks>
    /// <returns>宿主目标框架目录名，无法解析时为空</returns>
    internal static string? ResolveHostTargetFramework() => ParseFrameworkName(AppContext.TargetFrameworkName);

    /// <summary>
    /// 从运行时框架名解析目标框架目录名
    /// </summary>
    /// <remarks>
    /// .NETCoreApp 映射为 net 加版本号。
    /// .NETStandard 映射为 netstandard 加版本号。
    /// </remarks>
    /// <param name="frameworkName">运行时框架名，可为空</param>
    /// <returns>目标框架目录名，无法解析时为空</returns>
    internal static string? ParseFrameworkName(string? frameworkName)
    {
        if (string.IsNullOrWhiteSpace(frameworkName))
        {
            return null;
        }

        var index = frameworkName.LastIndexOf("=v", StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return null;
        }

        var version = frameworkName[(index + 2)..].Trim();
        if (version.Length == 0)
        {
            return null;
        }

        return frameworkName.StartsWith(".NETStandard", StringComparison.OrdinalIgnoreCase)
            ? PortablePrefix + version
            : TargetFrameworkPrefix + version;
    }

    /// <summary>
    /// 判断并解析目标框架目录名
    /// </summary>
    /// <remarks>
    /// 接受 net11、net11.0、net11.0-windows 与 netstandard2.1 等形态。
    /// </remarks>
    /// <param name="directoryName">目录名，可为空</param>
    /// <param name="targetFramework">解析出的目标框架目录名，失败时为空字符串</param>
    /// <returns>是目标框架目录时返回真</returns>
    internal static bool TryParse(string? directoryName, out string targetFramework)
    {
        targetFramework = string.Empty;
        if (string.IsNullOrWhiteSpace(directoryName))
        {
            return false;
        }

        var name = directoryName.Trim();
        if (name.StartsWith(PortablePrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (!IsVersion(name[PortablePrefix.Length..]))
            {
                return false;
            }

            targetFramework = name;
            return true;
        }

        if (!name.StartsWith(TargetFrameworkPrefix, StringComparison.OrdinalIgnoreCase) ||
            !IsVersion(name[TargetFrameworkPrefix.Length..]))
        {
            return false;
        }

        targetFramework = name;
        return true;
    }

    /// <summary>
    /// 判断候选目标框架能否在宿主运行时装载
    /// </summary>
    /// <remarks>
    /// netstandard 与未知宿主框架一律可装载。
    /// 其余候选要求主版本不高于宿主且平台后缀匹配当前系统。
    /// </remarks>
    /// <param name="targetFramework">候选目标框架目录名</param>
    /// <param name="hostTargetFramework">宿主运行时目标框架目录名，可为空</param>
    /// <returns>可装载时返回真</returns>
    internal static bool IsCompatible(string targetFramework, string? hostTargetFramework)
    {
        if (IsPortable(targetFramework) || hostTargetFramework is null)
        {
            return true;
        }

        return GetMajorVersion(targetFramework) <= GetMajorVersion(hostTargetFramework) &&
               IsPlatformSupported(GetPlatformSuffix(targetFramework));
    }

    /// <summary>
    /// 取目标框架的平台后缀
    /// </summary>
    /// <remarks>
    /// net11.0-windows 的后缀是 windows，net11.0 没有后缀。
    /// </remarks>
    /// <param name="targetFramework">目标框架目录名</param>
    /// <returns>平台后缀，没有后缀时为空</returns>
    private static string? GetPlatformSuffix(string targetFramework)
    {
        var separator = targetFramework.IndexOf('-', StringComparison.Ordinal);
        return separator < 0 || separator == targetFramework.Length - 1 ? null : targetFramework[(separator + 1)..];
    }

    /// <summary>
    /// 判断平台后缀能否在当前操作系统装载
    /// </summary>
    /// <remarks>
    /// 平台后缀可以带版本，例如 windows10.0.19041.0。
    /// 浏览器与 WASI 目标一律判不兼容，未知后缀按可装载处理。
    /// </remarks>
    /// <param name="platform">平台后缀，空表示不限定平台</param>
    /// <returns>可装载时返回真</returns>
    private static bool IsPlatformSupported(string? platform)
    {
        if (platform is null)
        {
            return true;
        }

        var name = platform.ToLowerInvariant();
        var versionStart = 0;
        while (versionStart < name.Length && !char.IsAsciiDigit(name[versionStart]))
        {
            versionStart++;
        }

        var head = name[..versionStart].TrimEnd('.');

        return head switch
        {
            "windows" => OperatingSystem.IsWindows(),
            "linux" => OperatingSystem.IsLinux(),
            "macos" or "maccatalyst" => OperatingSystem.IsMacOS(),
            "android" => OperatingSystem.IsAndroid(),
            "ios" => OperatingSystem.IsIOS(),
            "tvos" => OperatingSystem.IsTvOS(),
            "browser" or "wasi" => false,
            _ => true,
        };
    }

    /// <summary>
    /// 取候选目标框架的选择优先级
    /// </summary>
    /// <remarks>
    /// 0 是与宿主相同的目标框架。
    /// 1 是 netstandard，2 是其余目标框架。
    /// </remarks>
    /// <param name="targetFramework">候选目标框架目录名</param>
    /// <param name="hostTargetFramework">宿主运行时目标框架目录名，可为空</param>
    /// <returns>优先级数值，越小越优先</returns>
    internal static int GetPriority(string targetFramework, string? hostTargetFramework)
    {
        if (hostTargetFramework is not null &&
            string.Equals(targetFramework, hostTargetFramework, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return IsPortable(targetFramework) ? 1 : 2;
    }

    /// <summary>
    /// 取目标框架的主版本号
    /// </summary>
    /// <remarks>
    /// 解析不出数字时返回 0。
    /// 数字超出整数范围时返回 <see cref="int.MaxValue" />。
    /// </remarks>
    /// <param name="targetFramework">目标框架目录名</param>
    /// <returns>主版本号</returns>
    internal static int GetMajorVersion(string targetFramework)
    {
        var major = 0;
        var index = TargetFrameworkPrefix.Length;
        while (index < targetFramework.Length && char.IsAsciiDigit(targetFramework[index]))
        {
            var digit = targetFramework[index] - '0';
            if (major > (int.MaxValue - digit) / 10)
            {
                return int.MaxValue;
            }

            major = (major * 10) + digit;
            index++;
        }

        return major;
    }

    /// <summary>
    /// 判断是否可移植目标框架
    /// </summary>
    /// <param name="targetFramework">目标框架目录名</param>
    /// <returns>是 netstandard 时返回真</returns>
    private static bool IsPortable(string targetFramework) =>
        targetFramework.StartsWith(PortablePrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判断文本是否为版本号
    /// </summary>
    /// <remarks>
    /// 接受 10、10.0、10.0-windows 等形态。
    /// 平台后缀只允许字母、数字与点，且不能为空。
    /// </remarks>
    /// <param name="value">版本号文本</param>
    /// <returns>是版本号时返回真</returns>
    private static bool IsVersion(string value)
    {
        var digits = 0;
        var index = 0;
        while (index < value.Length && char.IsAsciiDigit(value[index]))
        {
            digits++;
            index++;
        }

        if (digits == 0)
        {
            return false;
        }

        if (index < value.Length && value[index] == '.')
        {
            index++;
            digits = 0;
            while (index < value.Length && char.IsAsciiDigit(value[index]))
            {
                digits++;
                index++;
            }

            if (digits == 0)
            {
                return false;
            }
        }

        if (index == value.Length)
        {
            return true;
        }

        if (value[index] != '-')
        {
            return false;
        }

        var suffixStart = index + 1;
        if (suffixStart >= value.Length
            || !char.IsAsciiLetterOrDigit(value[suffixStart])
            || !char.IsAsciiLetterOrDigit(value[^1]))
        {
            return false;
        }

        for (var suffix = suffixStart; suffix < value.Length; suffix++)
        {
            if (!char.IsAsciiLetterOrDigit(value[suffix]) && value[suffix] != '.')
            {
                return false;
            }
        }

        return true;
    }
}
