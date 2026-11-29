// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scanning;

/// <summary>
/// 插件特性发现结果
/// </summary>
/// <remarks>
/// 只返回名字与字符串数据，不含类型或特性实例。
/// 特性数据是 JSON 对象文本，键为构造参数名或命名参数成员名，值为字符串或空。
/// 类型与成员上的命中都记在声明类型上。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="TypeFullName">带特性的具体类型全名</param>
/// <param name="AttributeTypeName">特性类型全名</param>
/// <param name="AttributeData">特性数据</param>
public sealed record FurionPluginAttributedType(string PluginId, string TypeFullName, string AttributeTypeName, string AttributeData);
