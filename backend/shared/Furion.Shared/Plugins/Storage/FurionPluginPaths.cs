// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 插件路径安全校验
/// </summary>
/// <remarks>
/// 校验插件给出的相对路径，拒绝根路径、盘符、含冒号的段与父级穿越。
/// 目录请求允许空路径。
/// </remarks>
internal static class FurionPluginPaths
{
    /// <summary>
    /// 任意平台下文件名都不允许的字符
    /// </summary>
    private static readonly SearchValues<char> s_invalidEntryNameChars = SearchValues.Create("<>:\"|?*");

    /// <summary>
    /// 判断是否为安全的相对路径
    /// </summary>
    /// <remarks>
    /// 拒绝各平台文件名不允许的字符、Windows 保留设备名和尾点尾空格段。
    /// </remarks>
    /// <param name="path">待校验路径</param>
    /// <returns>安全时返回真，其余返回假</returns>
    internal static bool IsSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (Path.IsPathRooted(path) || path.StartsWith('/') || path.StartsWith('\\'))
        {
            return false;
        }

        var body = path.TrimEnd('/', '\\');
        if (body.Length == 0)
        {
            return false;
        }

        foreach (var segment in body.Split(['/', '\\'], StringSplitOptions.None))
        {
            if (segment is "." or ".." or ""
                || segment.Contains(':')
                || segment.AsSpan().IndexOfAny(s_invalidEntryNameChars) >= 0
                || segment.EndsWith('.')
                || segment.EndsWith(' ')
                || segment.Any(static character => character is < ' ' or '\u007F')
                || FurionReservedDeviceNames.IsReservedEntryName(segment))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 判断路径是否位于指定根目录之内
    /// </summary>
    /// <remarks>
    /// Windows 与 macOS 不区分大小写，其余平台区分。
    /// 含上级目录的写法不会绕过判断。
    /// </remarks>
    /// <param name="root">根目录</param>
    /// <param name="path">待判断路径</param>
    /// <returns>位于根目录之内或就是根目录时返回真</returns>
    /// <exception cref="ArgumentNullException">根目录或路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">根目录或路径为空或只含空白时抛出</exception>
    internal static bool IsWithin(string root, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var fullPath = Path.GetFullPath(path);
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return string.Equals(fullPath, fullRoot, comparison)
               || fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, comparison);
    }

    /// <summary>
    /// 判断是否为安全的 HTTP 相对路径
    /// </summary>
    /// <remarks>
    /// 拦截绝对地址、盘符与父级穿越，允许查询串、片段和路由通配符。
    /// </remarks>
    /// <param name="path">HTTP 相对路径</param>
    /// <returns>安全时返回真，其余返回假</returns>
    internal static bool IsSafeUrlPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.StartsWith('/') || path.StartsWith('\\'))
        {
            return false;
        }

        foreach (var segment in path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or ".." || segment.Contains(':'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 判断是否为安全的静态资源相对路径
    /// </summary>
    /// <remarks>
    /// 判断规则与 <see cref="IsSafeRelativePath"/> 相同，空路径按目录请求放行。
    /// </remarks>
    /// <param name="relativePath">目录请求时为空的相对路径</param>
    /// <returns>空路径或安全路径返回真</returns>
    internal static bool IsSafeAssetPath(string relativePath) =>
        relativePath.Length == 0 || IsSafeRelativePath(relativePath);

    /// <summary>
    /// 判断是否为安全的命令相对路径
    /// </summary>
    /// <param name="path">待校验路径</param>
    /// <returns>不含根路径、盘符、冒号段与父级穿越时返回真</returns>
    internal static bool IsSafeCommandPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.StartsWith('/') || path.StartsWith('\\'))
        {
            return false;
        }

        foreach (var segment in path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".." || segment.Contains(':'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 按系统 PATH 解析的运行时宿主命令名
    /// </summary>
    private static readonly string[] s_runtimeHostCommands =
        ["dotnet", "dotnet.exe", "node", "node.exe", "nodejs", "nodejs.exe"];

    /// <summary>
    /// 判断是否为运行时宿主命令
    /// </summary>
    /// <remarks>
    /// 只认 dotnet、node 与 nodejs，按系统 PATH 解析。
    /// </remarks>
    /// <param name="command">命令名</param>
    /// <returns>是运行时宿主命令时返回真</returns>
    internal static bool IsRuntimeHostCommand(string command) =>
        !string.IsNullOrWhiteSpace(command) &&
        s_runtimeHostCommands.Contains(command, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 判断是否为 Node.js 运行时命令
    /// </summary>
    /// <param name="command">命令名</param>
    /// <returns>是 Node.js 命令时返回真</returns>
    internal static bool IsNodeRuntimeHostCommand(string command) =>
        !string.IsNullOrWhiteSpace(command)
        && (command.Equals("node", StringComparison.OrdinalIgnoreCase)
            || command.Equals("node.exe", StringComparison.OrdinalIgnoreCase)
            || command.Equals("nodejs", StringComparison.OrdinalIgnoreCase)
            || command.Equals("nodejs.exe", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 判断命令是否声明为包内相对路径
    /// </summary>
    /// <remarks>
    /// 命令里出现目录分隔符就按包内相对路径处理。
    /// </remarks>
    /// <param name="command">命令名</param>
    /// <returns>含目录分隔符时返回真</returns>
    internal static bool IsPackageRelativeCommand(string command) =>
        !string.IsNullOrWhiteSpace(command) && (command.Contains('/') || command.Contains('\\'));

    /// <summary>
    /// 判断子路径是否指向资源根
    /// </summary>
    /// <param name="subpath">待判断子路径</param>
    /// <returns>为空、只含空白或只含斜杠时返回真</returns>
    internal static bool IsRootRequest(string? subpath) =>
        string.IsNullOrWhiteSpace(subpath) || subpath.Trim('/').Length == 0;

    /// <summary>
    /// 取路径的第一段
    /// </summary>
    /// <param name="path">路径，可带前导斜杠</param>
    /// <returns>第一段，空路径时为空串</returns>
    internal static string FirstSegment(string path)
    {
        var trimmed = path.TrimStart('/');
        var slash = trimmed.IndexOf('/');
        return slash < 0 ? trimmed : trimmed[..slash];
    }

    /// <summary>
    /// 判断归档条目名是否安全且跨平台可解压
    /// </summary>
    /// <remarks>
    /// 目录条目允许以斜杠结尾，段之间不允许空段。
    /// 非 NFC 归一化的名称一律拒绝，否则跨平台指向不同文件。
    /// 打包写侧与安装读侧共用本方法，两侧判定必须一致。
    /// </remarks>
    /// <param name="entryName">归档条目名</param>
    /// <returns>安全时返回真，其余返回假</returns>
    internal static bool IsSafeEntryName(string entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName) || Path.IsPathRooted(entryName))
        {
            return false;
        }

        if (entryName[0] is '/' or '\\')
        {
            return false;
        }

        if (!string.Equals(entryName, entryName.Normalize(NormalizationForm.FormC), StringComparison.Ordinal))
        {
            return false;
        }

        var body = entryName.TrimEnd('/', '\\');
        if (body.Length == 0 || body.Contains("//", StringComparison.Ordinal) ||
            body.Contains(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var segment in body.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or ".." || segment.EndsWith('.') || segment.EndsWith(' '))
            {
                return false;
            }

            if (segment.AsSpan().IndexOfAny(s_invalidEntryNameChars) >= 0 ||
                segment.Any(static character => character is < ' ' or '\u007F'))
            {
                return false;
            }

            if (FurionReservedDeviceNames.IsReservedEntryName(segment))
            {
                return false;
            }
        }

        return true;
    }
}
