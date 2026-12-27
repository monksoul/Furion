// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// Windows 保留设备名判定
/// </summary>
/// <remarks>
/// 保留设备名不能用作目录名或文件名。
/// 判定不区分大小写。
/// </remarks>
internal static class FurionReservedDeviceNames
{
    /// <summary>
    /// Windows 保留设备名集合
    /// </summary>
    private static readonly HashSet<string> s_names = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// 端口设备名前缀
    /// </summary>
    private static readonly string[] s_portPrefixes = ["COM", "LPT"];

    /// <summary>
    /// 判断完整名称是否为保留设备名
    /// </summary>
    /// <param name="name">待判定名称</param>
    /// <returns>命中保留设备名返回真</returns>
    internal static bool IsReservedName(string? name) =>
        !string.IsNullOrEmpty(name) && s_names.Contains(name);

    /// <summary>
    /// 保留设备名集合的字符跨度查找视图
    /// </summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_nameLookup =
        s_names.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>
    /// 判断路径段或归档条目段是否为保留设备名
    /// </summary>
    /// <remarks>
    /// 带扩展名的段取第一个点号前的名字判定，如 <c>CON.txt</c> 按 <c>CON</c> 判定。
    /// </remarks>
    /// <param name="segment">路径段或归档条目段</param>
    /// <returns>命中保留设备名返回真</returns>
    internal static bool IsReservedEntryName(string segment) => IsReservedEntryName(segment.AsSpan());

    /// <summary>
    /// 判断路径段或归档条目段是否为保留设备名
    /// </summary>
    /// <param name="segment">路径段或归档条目段</param>
    /// <returns>命中保留设备名返回真</returns>
    internal static bool IsReservedEntryName(ReadOnlySpan<char> segment)
    {
        if (segment.IsEmpty)
        {
            return false;
        }

        var dot = segment.IndexOf('.');
        return s_nameLookup.Contains(dot >= 0 ? segment[..dot] : segment);
    }

    /// <summary>
    /// 判断名称是否为保留设备名或端口设备名
    /// </summary>
    /// <remarks>
    /// 端口设备名按 COM 或 LPT 前缀加纯数字后缀判定。
    /// </remarks>
    /// <param name="name">待判定名称</param>
    /// <returns>命中保留设备名或端口设备名返回真</returns>
    internal static bool IsReservedPortName(string name)
    {
        if (IsReservedName(name))
        {
            return true;
        }

        if (name.Length < 4)
        {
            return false;
        }

        var prefix = name[..3];
        return s_portPrefixes.Any(prefixName => prefix.Equals(prefixName, StringComparison.OrdinalIgnoreCase))
            && name[3..].All(char.IsAsciiDigit);
    }
}
