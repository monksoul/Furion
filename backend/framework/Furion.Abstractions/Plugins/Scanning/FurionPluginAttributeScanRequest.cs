// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scanning;

/// <summary>
/// 特性扫描请求
/// </summary>
/// <remarks>
/// 一次只查一个特性类型。
/// 特性类型必须来自共享契约包，否则匹配不到。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="AttributeType">特性类型</param>
public sealed record FurionPluginAttributeScanRequest(string PluginId, Type AttributeType);
