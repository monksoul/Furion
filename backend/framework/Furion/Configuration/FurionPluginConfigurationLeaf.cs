// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 插件配置节里的一条叶子键值
/// </summary>
/// <param name="Key">相对插件配置节的键，段之间用冒号分隔</param>
/// <param name="Value">配置值，为空表示不显示明文</param>
/// <param name="IsNullLiteral">文档里写的是 null，为真时写入空值键，默认假</param>
internal readonly record struct FurionPluginConfigurationLeaf(string Key, string? Value, bool IsNullLiteral = false);
