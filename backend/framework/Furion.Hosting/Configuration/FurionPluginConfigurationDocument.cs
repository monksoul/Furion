// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 插件配置节的 JSON 文档
/// </summary>
/// <remarks>
/// 文档只含插件配置节下的键，不含宿主根配置。
/// 机密键的值固定为空，机密键清单另附。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Json">配置节的 JSON 对象文本</param>
/// <param name="SecretKeys">机密键清单，相对插件配置节</param>
public sealed record FurionPluginConfigurationDocument(string PluginId, string Json, IReadOnlyList<string> SecretKeys);
