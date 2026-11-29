// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scanning;

/// <summary>
/// 类型扫描请求
/// </summary>
/// <remarks>
/// 一次只查一个契约类型。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="ContractType">契约类型，可为开放泛型</param>
public sealed record FurionPluginTypeScanRequest(string PluginId, Type ContractType);
