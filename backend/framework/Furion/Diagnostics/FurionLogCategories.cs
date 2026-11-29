// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 大脑使用的日志类别名
/// </summary>
/// <remarks>
/// 插件写日志时用类型全名作类别。
/// </remarks>
internal static class FurionLogCategories
{
    /// <summary>
    /// 模块发现与装配
    /// </summary>
    public const string Modules = "Furion.Modules";

    /// <summary>
    /// 统一守卫与鉴权门
    /// </summary>
    public const string Watchdog = "Furion.Watchdog";

    /// <summary>
    /// 安全拒绝与审计
    /// </summary>
    public const string Security = "Furion.Security";

    /// <summary>
    /// MVC 控制器与视图
    /// </summary>
    public const string Mvc = "Furion.Mvc";

    /// <summary>
    /// 运行时缓存锚点
    /// </summary>
    public const string RuntimeCache = "Furion.RuntimeCache";

    /// <summary>
    /// JSON 序列化缓存锚点
    /// </summary>
    public const string JsonCache = "Furion.JsonCache";

    /// <summary>
    /// 编译器生成类型缓存锚点
    /// </summary>
    public const string CompilerCache = "Furion.CompilerCache";

    /// <summary>
    /// 插件专属日志类别前缀
    /// </summary>
    public const string PluginPrefix = "Furion.Plugin.";

    /// <summary>
    /// 拼接插件专属日志类别
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>形如 <c>Furion.Plugin.{插件标识}</c> 的日志类别</returns>
    public static string ForPlugin(string pluginId) => string.Concat(PluginPrefix, pluginId);
}
