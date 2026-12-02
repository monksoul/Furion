// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 已激活插件信息
/// </summary>
/// <remarks>
/// 只含插件标识、版本与程序集简名。
/// 不向调用方交出程序集或装载上下文句柄，强引用留在大脑内部。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Version">插件版本</param>
/// <param name="AssemblyName">插件程序集简名</param>
public sealed record FurionActivePluginSnapshot(string PluginId, string Version, string AssemblyName);
