// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;
using System.Text.RegularExpressions;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件目标 Furion 版本兼容判定
/// </summary>
/// <remarks>
/// 版本声明形如 6 或 6.0，表示插件基于哪个 Furion 大版本构建。
/// 为空表示未声明。
/// 声明不高于宿主大版本时放行，写法非法或高于宿主时拒绝安装。
/// </remarks>
internal static partial class FurionPluginHostVersion
{
    /// <summary>
    /// 宿主 Furion 大版本
    /// </summary>
    /// <remarks>
    /// 宿主大版本取平台程序集版本的主版本号。
    /// </remarks>
    internal static int HostMajorVersion { get; } = typeof(FurionPluginHostVersion).Assembly.GetName().Version!.Major;

    /// <summary>
    /// 尝试解析目标 Furion 版本声明
    /// </summary>
    /// <remarks>
    /// 只接受主版本与主版本加次版本两种写法。
    /// </remarks>
    /// <param name="targetFurionVersion">插件声明的目标 Furion 版本，可为空</param>
    /// <param name="majorVersion">解析出的大版本号，解析失败时为 0</param>
    /// <returns>解析成功返回真</returns>
    internal static bool TryParse(string? targetFurionVersion, out int majorVersion)
    {
        majorVersion = 0;
        if (string.IsNullOrEmpty(targetFurionVersion))
        {
            return false;
        }

        var text = targetFurionVersion.Trim();
        if (!VersionSyntax().IsMatch(text))
        {
            return false;
        }

        var separator = text.IndexOf('.');
        var majorText = separator < 0 ? text : text[..separator];
        return int.TryParse(majorText, NumberStyles.None, CultureInfo.InvariantCulture, out majorVersion);
    }

    /// <summary>
    /// 判断目标 Furion 版本声明能否装载
    /// </summary>
    /// <remarks>
    /// 为空即未声明，直接放行。
    /// 非空声明必须能解析出大版本且不高于宿主大版本。
    /// </remarks>
    /// <param name="targetFurionVersion">插件声明的目标 Furion 版本，可为空</param>
    /// <returns>能装载返回真</returns>
    internal static bool IsCompatible(string? targetFurionVersion) => targetFurionVersion is null || (TryParse(targetFurionVersion, out var majorVersion) && majorVersion <= HostMajorVersion);

    /// <summary>
    /// 校验目标 Furion 版本与宿主兼容
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="targetFurionVersion">插件声明的目标 Furion 版本</param>
    /// <exception cref="FurionPluginVersionException">目标版本写法非法或大版本高于宿主时抛出</exception>
    internal static void EnsureCompatible(string pluginId, string? targetFurionVersion)
    {
        if (!IsCompatible(targetFurionVersion))
        {
            throw FurionPluginVersionException.Incompatible(pluginId, targetFurionVersion!, HostMajorVersion);
        }
    }

    /// <summary>
    /// 目标 Furion 版本声明语法
    /// </summary>
    /// <returns>匹配版本声明的正则</returns>
    [GeneratedRegex(@"^[0-9]+(\.[0-9]+)?$")]
    private static partial Regex VersionSyntax();
}
