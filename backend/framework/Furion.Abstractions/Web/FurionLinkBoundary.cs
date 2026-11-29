// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web;

/// <summary>
/// 插件出站链接的边界地址
/// </summary>
/// <remarks>
/// 插件默认按根视角写路径，需要跳出当前插件槽位时用本类构造带标记的地址。
/// 宿主端点与根前端槽位写宿主根标记，跨插件目标按标准插件槽位拼接。
/// 标记只在本进程内有效，响应写出前由大脑还原。
/// </remarks>
public static class FurionLinkBoundary
{
    /// <summary>
    /// 宿主根地址标记前缀
    /// </summary>
    public const string HostRootScheme = "furion-host:";

    /// <summary>
    /// 跨插件地址标记前缀
    /// </summary>
    public const string PluginScheme = "furion-plugin:";

    /// <summary>
    /// 构造宿主根地址，忽略当前插件前缀
    /// </summary>
    /// <remarks>
    /// 响应写出前还原为宿主根路径，并保留宿主请求基址。
    /// 根前端槽位、管理控制台槽位与外层统一前缀的宿主端点都用本方法。
    /// </remarks>
    /// <param name="path">宿主根视角的绝对路径，例如 /health</param>
    /// <returns>带宿主根标记的地址</returns>
    /// <exception cref="ArgumentNullException">路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">路径为空白、协议相对或含控制字符时抛出</exception>
    public static string HostRoot(string path) => HostRootScheme + NormalizePath(path);

    /// <summary>
    /// 构造指向另一个插件的地址
    /// </summary>
    /// <remarks>
    /// 目标按标准插件槽位拼接为 {路由前缀}/{目标插件标识}/路径。
    /// 根前端与管理控制台槽位没有独立插件标识，改用 <see cref="HostRoot" /> 写完整路径。
    /// </remarks>
    /// <param name="pluginId">目标插件标识</param>
    /// <param name="path">目标插件根视角的绝对路径，例如 /users</param>
    /// <returns>带目标插件标记的地址</returns>
    /// <exception cref="ArgumentNullException">插件标识或路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或路径非法，或路径为协议相对时抛出</exception>
    public static string Plugin(string pluginId, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (pluginId.Contains('/', StringComparison.Ordinal) || pluginId.Contains(':', StringComparison.Ordinal)
            || pluginId.Any(char.IsWhiteSpace) || pluginId.Any(char.IsControl))
        {
            throw new ArgumentException("The target plugin id must be a plain identifier without separators or whitespace.", nameof(pluginId));
        }

        return PluginScheme + pluginId + ":" + NormalizePath(path);
    }

    /// <summary>
    /// 解析带标记的地址
    /// </summary>
    /// <param name="value">候选地址</param>
    /// <param name="isHostRoot">是否宿主根标记</param>
    /// <param name="pluginId">目标插件标识，宿主根标记时为空</param>
    /// <param name="path">去掉标记后的根视角路径</param>
    /// <returns>是带标记地址时返回真</returns>
    internal static bool TryParse(string value, out bool isHostRoot, out string? pluginId, out string path)
    {
        isHostRoot = false;
        pluginId = null;
        path = string.Empty;
        if (value.StartsWith(HostRootScheme, StringComparison.Ordinal))
        {
            isHostRoot = true;
            path = value[HostRootScheme.Length..];
            return true;
        }

        if (!value.StartsWith(PluginScheme, StringComparison.Ordinal))
        {
            return false;
        }

        var remainder = value[PluginScheme.Length..];
        var separator = remainder.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0)
        {
            return false;
        }

        pluginId = remainder[..separator];
        path = remainder[(separator + 1)..];
        return true;
    }

    /// <summary>
    /// 规范化根视角路径
    /// </summary>
    /// <param name="path">候选路径</param>
    /// <returns>以单个斜杠开头的路径</returns>
    /// <exception cref="ArgumentNullException">路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">路径为空白、协议相对或含控制字符时抛出</exception>
    private static string NormalizePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            throw new ArgumentException("The link path must not be protocol relative.", nameof(path));
        }

        if (path.Any(char.IsControl))
        {
            throw new ArgumentException("The link path must not contain control characters.", nameof(path));
        }

        return path[0] == '/' ? path : "/" + path;
    }
}
