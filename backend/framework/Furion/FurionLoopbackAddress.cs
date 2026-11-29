// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 本机回环地址
/// </summary>
/// <remarks>
/// 插件子进程与插件互调优先连本机回环地址。
/// </remarks>
internal static class FurionLoopbackAddress
{
    /// <summary>
    /// 回环地址主机名
    /// </summary>
    internal const string Host = "127.0.0.1";

    /// <summary>
    /// 回环地址的别名
    /// </summary>
    internal const string LocalHost = "localhost";

    /// <summary>
    /// 判断主机名是否为回环地址或别名
    /// </summary>
    /// <param name="host">主机名</param>
    /// <returns>是回环地址或别名时返回真</returns>
    internal static bool IsLoopbackHost(string? host)
        => string.Equals(host, LocalHost, StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, Host, StringComparison.Ordinal);

    /// <summary>
    /// 拼接回环地址的主机与端口
    /// </summary>
    /// <param name="port">端口，非正数时不带端口</param>
    /// <returns>主机加端口</returns>
    internal static string Authority(int port) => port > 0 ? Host + ":" + port : Host;

    /// <summary>
    /// 拼接回环 http 地址
    /// </summary>
    /// <param name="port">端口，非正数时不带端口</param>
    /// <param name="pathAndQuery">路径与查询串，可为空</param>
    /// <returns>完整回环地址</returns>
    internal static string Url(int port, string? pathAndQuery = null) => "http://" + Authority(port) + pathAndQuery;
}
