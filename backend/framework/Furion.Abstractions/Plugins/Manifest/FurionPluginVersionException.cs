// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件 Furion 版本兼容异常
/// </summary>
/// <remarks>
/// 插件声明的目标 Furion 版本或目标框架与当前宿主不兼容时抛出。
/// 调用方按错误码区分是哪一类不兼容。
/// </remarks>
public sealed class FurionPluginVersionException : FurionException
{
    /// <summary>
    /// 初始化版本兼容异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    private FurionPluginVersionException(string code, string message) : base(code, message)
    {
    }

    /// <summary>
    /// 目标 Furion 版本不兼容错误码
    /// </summary>
    public const string IncompatibleCode = "plugin.furion_version_incompatible";

    /// <summary>
    /// 目标框架不兼容错误码
    /// </summary>
    public const string RuntimeIncompatibleCode = "plugin.target_framework_incompatible";

    /// <summary>
    /// 创建目标 Furion 版本不兼容的异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="targetFurionVersion">插件声明的目标 Furion 版本</param>
    /// <param name="hostMajorVersion">宿主 Furion 大版本</param>
    /// <returns>版本兼容异常</returns>
    public static FurionPluginVersionException Incompatible(string pluginId, string targetFurionVersion, int hostMajorVersion) =>
        new(IncompatibleCode, $"Plugin '{pluginId}' targets Furion version '{targetFurionVersion}' which is newer than the host Furion {hostMajorVersion.ToString(CultureInfo.InvariantCulture)}.");

    /// <summary>
    /// 创建目标框架与宿主运行时不兼容的异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="targetFrameworks">插件声明与包内实际带的目标框架层</param>
    /// <param name="hostTargetFramework">宿主运行时目标框架，为空表示未知</param>
    /// <returns>版本兼容异常</returns>
    public static FurionPluginVersionException RuntimeIncompatible(string pluginId, IReadOnlyList<string> targetFrameworks, string? hostTargetFramework) =>
        new(RuntimeIncompatibleCode, $"Plugin '{pluginId}' declares target frameworks [{string.Join(", ", targetFrameworks)}] which are not loadable on host target framework '{hostTargetFramework ?? "unknown"}'.");
}
