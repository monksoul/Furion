// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 配置里的一条键值记录
/// </summary>
/// <remarks>
/// 提供程序是配置数据的来源，比如 JSON 文件或环境变量。
/// </remarks>
/// <param name="Key">配置键的完整路径</param>
/// <param name="Value">配置值，机密键一律为空</param>
/// <param name="IsSecret">是否机密键</param>
/// <param name="IsConfigured">是否配置了值</param>
/// <param name="IsOverridden">是否被优先级更高的提供程序盖住</param>
/// <param name="Provider">提供程序的类型名</param>
/// <param name="Origin">配置来自哪里，文件物理路径或来源短名</param>
public sealed record FurionConfigurationEntry(
    string Key,
    string? Value,
    bool IsSecret,
    bool IsConfigured,
    bool IsOverridden,
    string Provider,
    string Origin);
