// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using System.Text.RegularExpressions;

namespace Furion.Plugins.Identity;

/// <summary>
/// 插件标识规则
/// </summary>
internal static partial class FurionPluginIds
{
    /// <summary>
    /// 插件标识最大长度
    /// </summary>
    /// <remarks>
    /// 值为 128 个字符。
    /// </remarks>
    internal const int MaxLength = 128;

    /// <summary>
    /// 校验插件标识是否合法
    /// </summary>
    /// <remarks>
    /// 合法标识由小写字母、数字和连字符组成。
    /// 连字符不能出现在开头或结尾，也不能连续出现，长度不超过 128 个字符。
    /// Windows 保留设备名不能作为插件标识，否则安装目录无法创建。
    /// </remarks>
    /// <param name="pluginId">待校验的插件标识，可为空</param>
    /// <returns>合法返回真</returns>
    internal static bool IsValid(string? pluginId) =>
        pluginId is not null
        && pluginId.Length <= MaxLength
        && !FurionReservedDeviceNames.IsReservedName(pluginId)
        && IdRegex().IsMatch(pluginId);

    /// <summary>
    /// 大脑数据目录下保留的内部目录与文件名
    /// </summary>
    /// <remarks>
    /// 这些名字由大脑账本占用，不能作为插件标识。
    /// </remarks>
    private static readonly HashSet<string> s_reservedDataDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "records",
        "licenses",
        "trust",
        "integrity",
        "pending.json",
        "configuration.json",
        ".furion-data.lock",
        "management-audit",
        "dp-keys"
    };

    /// <summary>
    /// 判断插件标识是否与保留名字冲突
    /// </summary>
    /// <param name="pluginId">插件标识，可为空</param>
    /// <returns>冲突返回真</returns>
    internal static bool IsReservedDataDirectoryName(string? pluginId) =>
        !string.IsNullOrEmpty(pluginId) && s_reservedDataDirectoryNames.Contains(pluginId);

    /// <summary>
    /// 插件标识校验正则
    /// </summary>
    /// <returns>正则对象</returns>
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdRegex();
}
