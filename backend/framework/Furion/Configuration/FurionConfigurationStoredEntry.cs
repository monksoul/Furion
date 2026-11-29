// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 存储驱动使用的配置条目
/// </summary>
/// <param name="Key">配置键</param>
/// <param name="Value">配置值，机密值由具体驱动决定是否加密</param>
/// <param name="IsSecret">是否机密键</param>
internal sealed record FurionConfigurationStoredEntry(string Key, string? Value, bool IsSecret);
